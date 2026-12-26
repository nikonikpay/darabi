using System.Runtime.InteropServices;
namespace Mazesta.Diagnostics.Windows;

/// <summary>What a clean-up removed: the bytes of the files that are gone, how many, and how many stayed because Windows or a program holds them.</summary>
public sealed record CleanResult(long Bytes, int Deleted, int Kept)
{
    public static CleanResult operator +(CleanResult a, CleanResult b) => new(a.Bytes + b.Bytes, a.Deleted + b.Deleted, a.Kept + b.Kept);
}

/// <summary>
/// Windows' own left-overs: temporary files, error reports, the shader cache. Only the contents of a folder go, never the folder; a file in use
/// stays and is counted. The app runs as administrator and %TEMP% can be pointed anywhere by its owner, so a junction is removed as a link and
/// never followed, and a folder that holds Windows, programs or a person's files is refused outright.
/// </summary>
public static class Cleanup
{
    public const string UserTemp = "usertemp", WindowsTemp = "wintemp", ErrorReports = "wer", ShaderCache = "shader", Delivery = "delivery", Components = "components", Recycle = "recycle";

    /// <summary>The folders behind an item; empty for those Windows cleans with its own command. Self-contained .NET programs (this one too)
    /// unpack their libraries to %TEMP%\.net and load some only later, so that folder is left alone.</summary>
    public static IReadOnlyList<(string Folder, string? Skip)> Folders(string id)
    {
        static string Of(Environment.SpecialFolder f, string rest) => Path.Combine(Environment.GetFolderPath(f), rest);
        return id switch
        {
            UserTemp => [(Path.TrimEndingDirectorySeparator(Path.GetTempPath()), ".net")],
            WindowsTemp => [(Of(Environment.SpecialFolder.Windows, "Temp"), null)],
            ErrorReports => [(Of(Environment.SpecialFolder.CommonApplicationData, @"Microsoft\Windows\WER\ReportArchive"), null), (Of(Environment.SpecialFolder.CommonApplicationData, @"Microsoft\Windows\WER\ReportQueue"), null),
                (Of(Environment.SpecialFolder.LocalApplicationData, @"Microsoft\Windows\WER"), null)],
            ShaderCache => [(Of(Environment.SpecialFolder.LocalApplicationData, "D3DSCache"), null)],
            _ => [],
        };
    }

    /// <summary>True when emptying the folder cannot take Windows, programs or a person's own files with it: not a drive, not a folder that is
    /// (or holds) one of those, and not itself a link to somewhere else.</summary>
    public static bool MayEmpty(string folder)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (Path.GetPathRoot(full) is { } root && Path.TrimEndingDirectorySeparator(root).Length >= full.Length) return false;
        foreach (var f in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                     Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData,
                     Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyPictures })
        {
            var held = Environment.GetFolderPath(f);
            if (held.Length > 0 && (held + Path.DirectorySeparatorChar).StartsWith(full + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
        }
        var info = new DirectoryInfo(full);
        return !info.Exists || !info.Attributes.HasFlag(FileAttributes.ReparsePoint);
    }

    /// <summary>Deletes what is inside <paramref name="folder"/>, or with <paramref name="measure"/> only adds it up.</summary>
    public static CleanResult Empty(string folder, string? skip = null, bool measure = false, CancellationToken ct = default)
    {
        if (!MayEmpty(folder)) throw new InvalidOperationException($"Refusing to empty {folder}.");
        var dir = new DirectoryInfo(folder);
        return dir.Exists ? Walk(dir, skip, measure, ct) : new(0, 0, 0);
    }

    // ponytail: a folder swapped for a junction between being listed and being entered is not guarded against; open by handle if that ever matters.
    private static CleanResult Walk(DirectoryInfo dir, string? skip, bool measure, CancellationToken ct)
    {
        var total = new CleanResult(0, 0, 0);
        List<FileSystemInfo> entries;
        try { entries = dir.EnumerateFileSystemInfos().ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(0, 0, 1); }
        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            if (skip is not null && entry.Name.Equals(skip, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                bool link = entry.Attributes.HasFlag(FileAttributes.ReparsePoint);
                if (entry is DirectoryInfo sub)
                {
                    if (!link) total += Walk(sub, null, measure, ct);
                    // Without recursion: a junction goes as a link, a folder only once it is empty.
                    if (!measure) try { sub.Delete(); } catch (IOException) { }
                }
                else if (entry is FileInfo file)
                {
                    long size = link ? 0 : file.Length;
                    if (!measure)
                    {
                        if (file.IsReadOnly) file.IsReadOnly = false;
                        file.Delete();
                    }
                    total += new CleanResult(size, 1, 0);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { total += new CleanResult(0, 0, 1); }
        }
        return total;
    }

    /// <summary>What the Recycle Bin holds on all drives; null when Windows will not say.</summary>
    public static (long Bytes, long Items)? RecycleBin()
    {
        var info = new BinInfo { Size = Marshal.SizeOf<BinInfo>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? (info.Bytes, info.Items) : null;
    }

    /// <summary>Empties the Recycle Bin of all drives, without Windows' own questions: the page asks first. Null, or Windows' error code.</summary>
    public static string? EmptyRecycleBin()
    {
        if (RecycleBin() is { Items: 0 }) return null;
        int hr = SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);
        return hr == 0 ? null : $"0x{hr:X8}";
    }

    [StructLayout(LayoutKind.Sequential)] private struct BinInfo { public int Size; public long Bytes, Items; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")] private static extern int SHQueryRecycleBin(string? root, ref BinInfo info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHEmptyRecycleBinW")] private static extern int SHEmptyRecycleBin(IntPtr window, string? root, uint flags);
}
