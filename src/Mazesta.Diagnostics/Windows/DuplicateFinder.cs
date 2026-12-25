using System.Runtime.InteropServices; using System.Security.Cryptography; using Microsoft.Win32.SafeHandles;
namespace Mazesta.Diagnostics.Windows;

public sealed record DuplicateFile(string Path, DateTime Modified);
/// <summary>Files with the same content; every one but one is wasted space.</summary>
public sealed record DuplicateGroup(long Size, IReadOnlyList<DuplicateFile> Files) { public long Wasted => Size * (Files.Count - 1); }
public sealed record DuplicateScan(IReadOnlyList<DuplicateGroup> Groups, int FilesSeen, int Unreadable);
/// <summary>How a deletion ended: the ones now in the recycle bin, and the ones left alone with the reason ("last", "changed", "gone", "failed").</summary>
public sealed record DuplicateRemoval(IReadOnlyList<string> Removed, IReadOnlyList<(string Path, string Why)> Left);

/// <summary>
/// Files kept twice. Files are only opened when another one has exactly their size; then their first 64 KB is compared, and only what still agrees is read whole
/// (SHA-256), so a drive full of large films costs little. Two names of one file (hard links) are one file: deleting a name frees nothing. A cloud file that is not on
/// this disk is not read, since reading would download it. Windows's and the programs' own folders are passed over: their copies belong to them.
/// </summary>
public static class DuplicateFinder
{
    private const FileAttributes NotHere = FileAttributes.Offline | (FileAttributes)0x400000 | (FileAttributes)0x40000;   // recall on data access, recall on open
    private const int HeadBytes = 64 * 1024;

    public static DuplicateScan Find(IReadOnlyList<string> roots, long atLeast, IProgress<(string Step, double Part)>? progress, CancellationToken ct)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var bySize = new Dictionary<long, List<FileInfo>>(); int count = 0, unreadable = 0;
        var skip = Own().Where(o => !roots.Any(r => Inside(r, o))).ToList();   // a folder picked inside one of them is searched as asked
        var folders = new Stack<string>(roots);
        while (folders.TryPop(out var folder))
        {
            ct.ThrowIfCancellationRequested();
            if (skip.Any(s => Inside(folder, s))) continue;
            try
            {
                foreach (var e in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                {
                    if (e.Attributes.HasFlag(FileAttributes.ReparsePoint) && (e is DirectoryInfo || e.LinkTarget is not null)) continue;   // a link leads to files met elsewhere
                    if (e is DirectoryInfo) { if (!e.Name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) && !e.Name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)) folders.Push(e.FullName); continue; }
                    var f = (FileInfo)e; if (++count % 2000 == 0) progress?.Report(("list", count));
                    if (f.Length < Math.Max(1, atLeast) || (f.Attributes & NotHere) != 0 || !seen.Add(f.FullName)) continue;
                    if (!bySize.TryGetValue(f.Length, out var list)) bySize[f.Length] = list = []; list.Add(f);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { unreadable++; }
        }
        var candidates = bySize.Values.Where(l => l.Count > 1).ToList(); long total = Math.Max(1, candidates.Sum(l => l.Sum(f => f.Length))), done = 0;
        var groups = new List<DuplicateGroup>();
        foreach (var same in candidates)
        {
            var real = new Dictionary<(uint, ulong), FileInfo>();
            foreach (var f in same) { if (Identity(f.FullName) is { } id) real.TryAdd(id, f); else unreadable++; }
            foreach (var head in Alike(real.Values, HeadBytes))
                foreach (var whole in same[0].Length <= HeadBytes ? [head] : Alike(head, long.MaxValue))
                    groups.Add(new(same[0].Length, [.. whole.Select(f => new DuplicateFile(f.FullName, f.LastWriteTime)).OrderBy(f => f.Modified).ThenBy(f => f.Path.Length)]));
            done += same.Sum(f => f.Length); progress?.Report(("compare", done / (double)total));
        }
        return new([.. groups.OrderByDescending(g => g.Wasted)], count, unreadable);

        List<List<FileInfo>> Alike(IEnumerable<FileInfo> files, long bytes)
        {
            var by = new Dictionary<string, List<FileInfo>>();
            foreach (var f in files)
            {
                if (Hash(f.FullName, bytes, ct) is not { } h) { unreadable++; continue; }
                if (!by.TryGetValue(h, out var l)) by[h] = l = []; l.Add(f);
            }
            return [.. by.Values.Where(l => l.Count > 1)];
        }
    }

    /// <summary>Puts the chosen copies into the recycle bin. One of every group always stays, and a file that changed since the search is left alone, whatever was asked.</summary>
    public static DuplicateRemoval Remove(IReadOnlyList<DuplicateGroup> groups, IReadOnlySet<string> chosen, Func<string, bool>? recycle = null)
    {
        recycle ??= Recycle; var removed = new List<string>(); var left = new List<(string, string)>();
        foreach (var g in groups)
        {
            bool Same(DuplicateFile f) { var i = new FileInfo(f.Path); return i.Exists && i.Length == g.Size && i.LastWriteTime == f.Modified; }
            int standing = g.Files.Count(f => !chosen.Contains(f.Path) && Same(f));
            foreach (var f in g.Files.Where(f => chosen.Contains(f.Path)))
                if (!File.Exists(f.Path)) left.Add((f.Path, "gone"));
                else if (!Same(f)) left.Add((f.Path, "changed"));
                else if (standing == 0) { standing++; left.Add((f.Path, "last")); }
                else if (recycle(f.Path) && !File.Exists(f.Path)) removed.Add(f.Path);
                else left.Add((f.Path, "failed"));
        }
        return new(removed, left);
    }

    private static IEnumerable<string> Own() => new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData }
        .Select(Environment.GetFolderPath).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
    private static bool Inside(string path, string folder) => (path.TrimEnd('\\') + "\\").StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    private static string? Hash(string path, long bytes, CancellationToken ct)
    {
        try
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan); using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[(int)Math.Min(bytes, 1 << 20)]; long left = bytes;
            while (left > 0) { ct.ThrowIfCancellationRequested(); int n = s.Read(buffer, 0, (int)Math.Min(left, buffer.Length)); if (n == 0) break; sha.AppendData(buffer, 0, n); left -= n; }
            return Convert.ToHexString(sha.GetHashAndReset());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static (uint, ulong)? Identity(string path)
    {
        try { using var h = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); return GetFileInformationByHandle(h, out var i) ? (i.Volume, (ulong)i.IndexHigh << 32 | i.IndexLow) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // FO_DELETE; ALLOWUNDO, NOCONFIRMATION, SILENT, NOERRORUI, and WANTNUKEWARNING: where a drive has no recycle bin Windows asks before it deletes for good
    private static bool Recycle(string path)
    {
        var op = new ShFileOp { Func = 3, From = path + "\0\0", Flags = 0x40 | 0x10 | 0x4 | 0x400 | 0x4000 };
        return SHFileOperation(ref op) == 0 && !op.Aborted;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct ShFileOp { public nint Window; public uint Func; [MarshalAs(UnmanagedType.LPWStr)] public string From; [MarshalAs(UnmanagedType.LPWStr)] public string? To; public ushort Flags; [MarshalAs(UnmanagedType.Bool)] public bool Aborted; public nint Mappings; [MarshalAs(UnmanagedType.LPWStr)] public string? Title; }
    [StructLayout(LayoutKind.Sequential)] private struct FileInformation { public uint Attributes; public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written; public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHFileOperation(ref ShFileOp op);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation info);
}
