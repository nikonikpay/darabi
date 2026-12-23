using System.Buffers.Binary; using System.IO.Compression; using System.Text; using System.Text.Json; using System.Xml;
namespace Mazesta.Core.Pictures;

/// <summary>What a Premiere Pro or After Effects project is made of: the names of its sequences or compositions, and of the files it uses. Those projects keep no picture inside, so this is what can truthfully be shown of them.</summary>
public sealed record ProjectList(IReadOnlyList<string> Scenes, IReadOnlyList<string> Files)
{
    private const int Most = 200, MostAep = 256 << 20;

    /// <param name="ext">the file's extension, with its dot; null for any other kind or a damaged file</param>
    public static ProjectList? Read(Stream file, string ext)
    {
        try { return ext.ToLowerInvariant() switch { ".prproj" => Premiere(file), ".aep" or ".aet" => AfterEffects(file), _ => null }; }
        catch (Exception e) when (e is XmlException or InvalidDataException or EndOfStreamException or ArgumentOutOfRangeException or JsonException) { return null; }
    }

    // XML packed with gzip (a very old one is plain), read as it unpacks: a long project is hundreds of megabytes of it
    private static ProjectList? Premiere(Stream file)
    {
        bool packed = file.ReadByte() == 0x1F; file.Position = 0; using var xml = XmlReader.Create(packed ? new GZipStream(file, CompressionMode.Decompress, leaveOpen: true) : file, new() { DtdProcessing = DtdProcessing.Prohibit, CheckCharacters = false, XmlResolver = null });
        if (xml.MoveToContent() != XmlNodeType.Element || xml.Name != "PremiereData") return null;
        List<string> scenes = [], files = []; int sequence = -1;
        while (xml.Read() && files.Count < Most)
        {
            if (sequence >= 0 && xml.NodeType == XmlNodeType.EndElement && xml.Depth == sequence) sequence = -1;
            if (xml.NodeType != XmlNodeType.Element || xml.IsEmptyElement) continue;
            if (xml.Name == "Sequence" && xml.Depth == 1) sequence = xml.Depth;
            else if (xml.Name == "Name" && xml.Depth == sequence + 1 && sequence >= 0) Add(scenes, Text(xml));
            else if (xml.Name == "ActualMediaFilePath") Add(files, Last(Text(xml)));
        }
        return new(scenes, files);
    }

    private static string Text(XmlReader x) => x.Read() && x.NodeType == XmlNodeType.Text ? x.Value : "";
    private static string Last(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
    private static void Add(List<string> to, string name) { if (name.Length > 0 && to.Count < Most && !to.Contains(name)) to.Add(name); }

    // chunks inside chunks, sizes with the high byte first: an item's kind is the first number of "idta" (4: a composition), its name the "Utf8" after it; a file's place is JSON in "alas"
    private static ProjectList? AfterEffects(Stream file)
    {
        if (file.Length > MostAep) return null;
        var b = new byte[file.Length]; file.ReadExactly(b); if (b.Length < 12 || !b.AsSpan().StartsWith("RIFX"u8)) return null;
        List<string> scenes = [], files = []; Walk(12, b.Length, 0); return new(scenes, files);

        void Walk(int at, int end, int deep)
        {
            int kind = 0;
            while (at + 8 <= end)
            {
                var id = b.AsSpan(at, 4); long size = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at + 4)); int from = at + 8; if (from + size > end) return;
                if (id.SequenceEqual("LIST"u8)) { if (size >= 4 && deep < 40) Walk(from + 4, from + (int)size, deep + 1); }
                else if (id.SequenceEqual("idta"u8) && size >= 2) kind = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(from));
                else if (id.SequenceEqual("Utf8"u8)) { if (kind == 4) Add(scenes, Encoding.UTF8.GetString(b, from, (int)size)); kind = 0; }
                else if (id.SequenceEqual("alas"u8) && JsonDocument.Parse(b.AsMemory(from, (int)size)) is var place) using (place) if (place.RootElement.TryGetProperty("fullpath", out var p)) Add(files, Last(p.GetString() ?? ""));
                at = from + (int)size + (int)(size & 1);
            }
        }
    }
}
