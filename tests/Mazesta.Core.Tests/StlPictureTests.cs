using System.Buffers.Binary; using System.IO.Compression; using System.Text; using Mazesta.Core.Pictures; using Xunit;
namespace Mazesta.Core.Tests;

public class StlPictureTests
{
    // a pyramid: a square floor of two triangles and four sides
    private static readonly float[][] Sides = [[0, 0, 0, 1, 1, 0, 1, 0, 0], [0, 0, 0, 0, 1, 0, 1, 1, 0], [0, 0, 0, 1, 0, 0, .5f, .5f, 1], [1, 0, 0, 1, 1, 0, .5f, .5f, 1], [1, 1, 0, 0, 1, 0, .5f, .5f, 1], [0, 1, 0, 0, 0, 0, .5f, .5f, 1]];
    private static MemoryStream Binary(int title, float[][] sides)
    {
        var b = new byte[title + 4 + 50 * sides.Length]; "solid by a program"u8.CopyTo(b); BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(title), sides.Length);
        for (int i = 0; i < sides.Length; i++) for (int n = 0; n < 9; n++) BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(title + 4 + 50 * i + 12 + 4 * n), sides[i][n]); return new(b);
    }
    private static MemoryStream Text() => new(Encoding.ASCII.GetBytes("solid p\n" + string.Concat(Sides.Select(s => FormattableString.Invariant($" facet normal 0 0 0\n  outer loop\n   vertex {s[0]} {s[1]} {s[2]}\n   vertex {s[3]}  {s[4]} {s[5]:e6}\n   vertex {s[6]} {s[7]} {s[8]}\n  endloop\n endfacet\n"))) + "endsolid p\n"));

    [Fact]
    public void Binary_and_text_files_draw_the_same_solid_shape()
    {
        byte[] a = StlPicture.Draw(Binary(80, Sides), 64)!, b = StlPicture.Draw(Text(), 64)!; Assert.Equal(a, b); Assert.Equal(a, StlPicture.Draw(Binary(87, Sides), 64));
        int drawn = 0; for (int i = 3; i < a.Length; i += 4) if (a[i] == 255) drawn++; Assert.InRange(drawn, 900, 2600);
        for (int y = 0; y < 64; y++) { var row = Enumerable.Range(0, 64).Where(x => a[4 * (y * 64 + x) + 3] == 255).ToArray(); if (row.Length > 0) Assert.Equal(row.Length, row[^1] - row[0] + 1); }   // no holes between the triangles
    }

    [Fact] public void Broken_points_are_left_out() { float[] bad = [float.NaN, 0, 0, 1, 1, 1, float.PositiveInfinity, 0, 0]; Assert.Equal(StlPicture.Draw(Binary(80, Sides), 32), StlPicture.Draw(Binary(80, [.. Sides, bad]), 32)); }
    [Fact] public void What_is_no_model_gives_nothing() { Assert.Null(StlPicture.Draw(new MemoryStream(), 32)); Assert.Null(StlPicture.Draw(new MemoryStream(new byte[500]), 32)); Assert.Null(StlPicture.Draw(new MemoryStream("solid x\nendsolid x"u8.ToArray()), 32)); Assert.Null(StlPicture.Draw(Binary(80, Sides), 32, () => true)); }

    [Fact]
    public void A_packed_Blender_file_gives_its_picture()
    {
        var b = new byte[12 + 24 + 8 + 16 + 64]; "BLENDER-v279"u8.CopyTo(b); "TEST"u8.CopyTo(b.AsSpan(12)); b[16] = 24; b[36] = 2; b[40] = 2; b.AsSpan(44, 16).Fill(200);
        var packed = new MemoryStream(); using (var z = new GZipStream(packed, CompressionMode.Compress, true)) z.Write(b); packed.Position = 0;
        Assert.NotNull(FileThumbs.Read(new MemoryStream(b), ".blend")); Assert.Equal(FileThumbs.Read(new MemoryStream(b), ".blend"), FileThumbs.Read(packed, ".blend"));
    }
}
