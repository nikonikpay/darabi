using System.Text; using Mazesta.Core.Pictures; using Xunit;
namespace Mazesta.Core.Tests;

public class PicturesTests
{
    // a 2×1 Photoshop file: the colour planes one after another, as the merged picture is stored
    private static byte[] Psd(int mode, int channels, byte[] planes, bool rle = false, short layers = 1, bool? merged = null, int depth = 8, uint width = 2)
    {
        var o = new List<byte>(); void B(params byte[] b) => o.AddRange(b); void U16(int v) => B((byte)(v >> 8), (byte)v); void U32(uint v) { U16((int)(v >> 16)); U16((int)(v & 0xFFFF)); }
        B("8BPS"u8.ToArray()); U16(1); B(new byte[6]); U16(channels); U32(1); U32(width); U16(depth); U16(mode); U32(0);
        var res = new List<byte>(); res.AddRange([.. "8BIM"u8, 0x03, 0xED, 0, 0, 0, 0, 0, 4, 1, 44, 0, 0]);   // 300 dots per inch
        if (merged is { } m) res.AddRange([.. "8BIM"u8, 0x04, 0x21, 0, 0, 0, 0, 0, 5, 0, 0, 0, 1, m ? (byte)1 : (byte)0, 0]);
        U32((uint)res.Count); B([.. res]); U32(6); U32(2); U16(layers); U16(rle ? 1 : 0);
        if (rle) { for (int c = 0; c < channels; c++) U16(2); for (int c = 0; c < channels; c++) B(0xFF, planes[c]); } else B(planes);
        return [.. o];
    }
    private static PsdPicture Read(byte[] f, bool alpha = false) => PsdPicture.Read(new MemoryStream(f), alpha);

    [Fact] public void A_photoshop_files_merged_picture_is_read_plain_and_packed()
    {
        var p = Read(Psd(3, 3, [10, 11, 20, 21, 30, 31], merged: true)); Assert.Equal([30, 20, 10, 255, 31, 21, 11, 255], p.Pixels); Assert.Equal((2, 1, 300), (p.Width, p.Height, p.Dpi));
        Assert.Equal([30, 20, 10, 255, 30, 20, 10, 255], Read(Psd(3, 3, [10, 20, 30], rle: true)).Pixels);
        Assert.Equal([7, 7, 7, 255, 9, 9, 9, 255], Read(Psd(1, 1, [7, 9])).Pixels);
        Assert.Equal([0x12, 0x12, 0x12, 255, 0x56, 0x56, 0x56, 255], Read(Psd(1, 1, [0x12, 0x34, 0x56, 0x78], depth: 16)).Pixels);
        var ink = Read(Psd(4, 4, [255, 0, 255, 255, 255, 255, 255, 255])); Assert.True(ink.Cmyk); Assert.Equal([0, 0, 0, 0, 255, 0, 0, 0], ink.Pixels);   // the second pixel is full cyan
    }

    [Fact] public void See_through_parts_are_kept_for_png_and_white_elsewhere()
    {
        byte[] planes = [255, 255, 127, 255, 127, 255, 128, 0];   // half-clear red as Photoshop stores it over white, then nothing
        Assert.Equal([0, 0, 255, 128, 0, 0, 0, 0], Read(Psd(3, 4, planes, layers: -1), alpha: true).Pixels);
        Assert.Equal([127, 127, 255, 255, 255, 255, 255, 255], Read(Psd(3, 4, planes, layers: -1)).Pixels);
        Assert.False(Read(Psd(3, 4, planes, layers: 1), alpha: true).Alpha);   // an extra channel that is a saved selection, not transparency
    }

    [Fact] public void A_photoshop_file_it_cannot_show_is_refused_with_the_reason()
    {
        Assert.Equal("merged", Assert.Throws<NotSupportedException>(() => Read(Psd(3, 3, new byte[6], merged: false))).Message);
        Assert.Equal("mode", Assert.Throws<NotSupportedException>(() => Read(Psd(9, 3, new byte[6]))).Message);
        Assert.Equal("size", Assert.Throws<NotSupportedException>(() => Read(Psd(3, 3, new byte[6], width: 400_000))).Message);
        var whole = Psd(3, 3, [1, 2, 3], rle: true); for (int n = 0; n < whole.Length; n++) Assert.Throws<InvalidDataException>(() => Read(whole[..n]));
    }

    [Fact] public void A_pdf_of_pictures_points_at_each_of_its_objects()
    {
        var to = new MemoryStream(); using (var pdf = new PdfOfPictures(to)) { pdf.Page([1, 2, 3], 600, 300, 300); pdf.Page([4, 5], 10, 10, 72); }
        string s = Encoding.Latin1.GetString(to.ToArray()); Assert.Contains("/Count 2 /Kids [3 0 R 6 0 R]", s); Assert.Contains("/MediaBox [0 0 144 72]", s);
        int table = int.Parse(s.Split("startxref\n")[1].Split('\n')[0]); Assert.StartsWith("xref\n0 9\n", s[table..]);
        var rows = s[table..].Split('\n')[3..11]; for (int i = 0; i < rows.Length; i++) Assert.StartsWith($"{i + 1} 0 obj", s[int.Parse(rows[i][..10])..]);
    }

    [Fact] public void What_is_made_never_takes_a_name_in_use()
    {
        Assert.Equal(@"C:\a\x (2).jpg", ConvertFiles.Beside(@"C:\a\x.psd", ".jpg", p => p == @"C:\a\x.jpg")); Assert.Equal(@"C:\a\x", ConvertFiles.Beside(@"C:\a\x.pdf", "", _ => false));
        Assert.Equal("x - 07.png", ConvertFiles.PageName(@"C:\a\x.pdf", 7, 12, ".png")); Assert.True(ConvertFiles.Already("a.JPEG", ".jpg")); Assert.True(ConvertFiles.Takes("A.PSD")); Assert.False(ConvertFiles.Takes("a.docx"));
    }

    [Fact] public void The_picture_a_design_program_keeps_in_its_file_is_found()
    {
        static byte[] Le(int v) => BitConverter.GetBytes(v); static byte[]? Find(byte[] f, string ext) => FileThumbs.Read(new MemoryStream(f), ext);
        byte[] dib = [.. Le(40), .. Le(1), .. Le(1), 1, 0, 24, 0, .. new byte[24], 1, 2, 3, 0], mark = [0x1F, 0x25, 0x6D, 0x07, 0xD4, 0x36, 0x28, 0x28, 0x9D, 0x57, 0xCA, 0x3F, 0x9D, 0x44, 0x10, 0x2B];
        byte[] dwg = [.. "AC1015"u8, .. new byte[7], .. Le(32), .. new byte[15], .. mark, .. Le(0), 1, 2, .. Le(62), .. Le(dib.Length), .. dib];
        var bmp = Find(dwg, ".DWG")!; Assert.Equal("BM"u8.ToArray(), bmp[..2]); Assert.Equal(54, BitConverter.ToInt32(bmp, 10)); Assert.Equal(dib, bmp[14..]);
        byte[] blend = [.. "BLENDER-v405"u8, .. "TEST"u8, .. Le(12), .. new byte[16], .. Le(1), .. Le(1), 10, 20, 30, 255, .. new byte[40]]; Assert.Equal([30, 20, 10, 255], Find(blend, ".blend")![54..]);
        Assert.Equal([1, 2, 3], Find("%PDF <xmpGImg:image>AQ&#xA;ID</xmpGImg:image>"u8.ToArray(), ".ai"));
        var hex = "%" + new string('0', 1530) + "0A0B0C" + "\r\n%FD03FFFF"; var old = Find(Encoding.ASCII.GetBytes($"%AI7_Thumbnail: 2 2 8\r\n%%BeginData: 9 Hex Bytes\r\n{hex}\r\n%%EndData"), ".ai")!; Assert.Equal([12, 11, 10, 255], old[54..58]); Assert.Equal(70, old.Length);
        Assert.Null(Find(dwg[..70], ".dwg")); Assert.Null(Find([1, 2, 3], ".blend")); Assert.Null(Find(dwg, ".xyz")); Assert.Null(Find([.. "PK"u8, 1, 2, 3], ".cdr")); Assert.Null(FileThumbs.Summary(new byte[50]));
    }

    [Fact] public void A_video_project_tells_its_sequences_and_files()
    {
        var xml = Encoding.UTF8.GetBytes("""<PremiereData Version="3"><Project><Name>not this</Name></Project><Sequence ObjectUID="1"><Node><Name>nor this</Name></Node><Name>Cut 1</Name></Sequence><Media><ActualMediaFilePath>D:\a\one.mp4</ActualMediaFilePath></Media><Media><ActualMediaFilePath>D:\a\one.mp4</ActualMediaFilePath></Media></PremiereData>""");
        var ms = new MemoryStream(); using (var z = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Compress, true)) z.Write(xml); ms.Position = 0;
        var p = ProjectList.Read(ms, ".prproj")!; Assert.Equal(["Cut 1"], p.Scenes); Assert.Equal(["one.mp4"], p.Files);
        static byte[] C(string id, byte[] d) => [.. Encoding.ASCII.GetBytes(id), 0, 0, (byte)(d.Length >> 8), (byte)d.Length, .. d, .. new byte[d.Length & 1]];
        byte[] body = [.. "Egg!"u8, .. C("LIST", [.. "Item"u8, .. C("idta", [0, 4]), .. C("Utf8", "Intro"u8.ToArray())]), .. C("LIST", [.. "Item"u8, .. C("idta", [0, 7]), .. C("Utf8", "x"u8.ToArray()), .. C("alas", """{"fullpath":"C:\\v\\b.mov"}"""u8.ToArray())])];
        var a = ProjectList.Read(new MemoryStream(C("RIFX", body)), ".aep")!; Assert.Equal(["Intro"], a.Scenes); Assert.Equal(["b.mov"], a.Files);
        Assert.Null(ProjectList.Read(new MemoryStream([1, 2, 3]), ".aep")); Assert.Null(ProjectList.Read(new MemoryStream([1, 2, 3]), ".prproj"));
    }
}
