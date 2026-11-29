using Xunit; using Mazesta.Core.Cooler;
namespace Mazesta.Core.Tests;

/// <summary>The upload's bytes, checked against the values the published capture and its code state (see docs/RESEARCH-COOLER-SCREEN.md).</summary>
public class MystiqueUploadTests
{
    private const string Id = "0123456789abcdef0123456789abcdef";
    private static byte[] Jpeg(int length) => [.. Enumerable.Range(0, length).Select(i => (byte)(i * 7))];
    private static byte[] Payload(UploadStep s, int length) => s.Bytes[3..(3 + length)];

    [Fact] public void A_still_pictures_header_carries_its_length_and_both_sums()
    {
        byte[] jpeg = Jpeg(300), h = MystiqueUpload.Header(jpeg, 1, 500, 0, Id);
        int sum = jpeg.Sum(b => b) % 65536;
        Assert.Equal(64, h.Length); Assert.Equal("DCLd"u8.ToArray(), h[..4]);
        Assert.Equal(new byte[] { 1, 0x2C, 1, 0, 0, (byte)sum, (byte)(sum >> 8), 0, 0, 0, 0, 0, 0 }, h[4..17]);
        Assert.Equal(Id, System.Text.Encoding.ASCII.GetString(h, 20, 32));
        int own = h[..62].Sum(b => b) % 65536; Assert.Equal(new[] { (byte)own, (byte)(own >> 8) }, h[62..]);
    }

    [Fact] public void An_animations_header_says_the_count_the_rounds_time_and_which_frame()
    {
        var h = MystiqueUpload.Header(Jpeg(64), 12, 858, 3, Id);
        Assert.Equal(2, h[4]); Assert.Equal(12, h[13]); Assert.Equal(new byte[] { 0x5A, 0x03 }, h[15..17]); Assert.Equal(3, h[17]);
        Assert.Equal(20, MystiqueUpload.Header(Jpeg(64), 2, 0, 0, Id)[15]);   // never under the smallest round
    }

    [Fact] public void The_plan_opens_as_the_makers_program_does_then_erases_begins_and_commits()
    {
        var plan = MystiqueUpload.Plan([new(Jpeg(130), 0)], new DateTime(2026, 11, 29, 13, 5, 9));
        var commands = plan.Where(s => s.Command).Select(s => s.Bytes[2]).ToArray();
        Assert.Equal(new byte[] { 0x12, 0x02, 0x03, 0x04, 0x07, 0x08, 0x05, 0x0B, 0x06, 0x15, 0x16, 0x17, 0x0A, 0x14, 0x0F, 0x08, 0x0A, 0x10, 0x12 }, commands);
        Assert.All(plan.Where(s => s.Command), s => { Assert.Equal(48, s.Bytes.Length); Assert.Equal(s.Bytes[2] == 0x10, s.StatusPipe); });
        Assert.Equal(new byte[] { 1, 1, 0, 0, 0x46 }, Payload(plan[1], 5));
        Assert.Equal(new byte[] { 0xEA, 0x07, 11, 29, 13, 5, 9 }, Payload(plan[12], 7));
        Assert.Equal(1, Payload(plan.Last(s => s.Command && s.Bytes[2] == 0x08), 1)[0]);
        Assert.All(plan.Where(s => s.Command && s.Bytes[2] is 0x14 or 0x0F), s => Assert.All(s.Bytes[3..42], b => Assert.Equal(0, b)));
    }

    [Fact] public void Each_frame_is_a_header_and_its_picture_in_pieces_then_the_finishing_line()
    {
        byte[] a = Jpeg(130), b = Jpeg(64);
        var data = MystiqueUpload.Plan([new(a, 100), new(b, 100)], DateTime.Now).Where(s => !s.Command).ToList();
        Assert.Equal(new[] { 64, 64, 64, 2, 64, 64, 55 }, data.Select(s => s.Bytes.Length));
        Assert.Equal(a, data.Skip(1).Take(3).SelectMany(s => s.Bytes)); Assert.Equal(b, data[5].Bytes);
        Assert.Equal("dcldfinish"u8.ToArray(), data[^1].Bytes[..10]); Assert.All(data[^1].Bytes[10..], x => Assert.Equal(0, x));
        Assert.Equal(new[] { 0, 0, 0, 0, 1, 1, 1 }, data.Select(s => s.Frame));
    }

    [Fact] public void Every_frame_carries_the_time_of_the_whole_round()
    {
        static int[] Times(params int[] delays) => [.. MystiqueUpload.Plan([.. delays.Select(d => new ScreenFrame(Jpeg(10), d))], DateTime.Now)
            .Where(s => !s.Command && s.Bytes.Length == 64 && s.Bytes[0] == (byte)'D').Select(s => s.Bytes[15] | (s.Bytes[16] << 8))];
        Assert.Equal(new[] { 4000, 4000, 4000, 4000 }, Times(1000, 1000, 1000, 1000));
        Assert.Equal(new[] { 65535, 65535 }, Times(60000, 60000));
    }

    [Fact] public void Nothing_is_planned_for_no_frames_too_many_or_an_empty_one()
    {
        Assert.Throws<ArgumentException>(() => MystiqueUpload.Plan([], DateTime.Now));
        Assert.Throws<ArgumentException>(() => MystiqueUpload.Plan([.. Enumerable.Repeat(new ScreenFrame(Jpeg(10), 50), 256)], DateTime.Now));
        Assert.Throws<ArgumentException>(() => MystiqueUpload.Plan([new([], 0)], DateTime.Now));
    }

    private sealed class Wire(int failAt = -1) : ICoolerWire
    {
        public readonly List<byte> Asked = []; public int Written, Count;
        public void Ask(byte[] packet, bool statusPipe) { if (Count++ == failAt) throw new IOException("no answer"); Asked.Add(packet[2]); }
        public void Write(byte[] bytes) { Count++; Written++; }
    }

    [Fact] public void A_failure_before_the_erase_says_nothing_was_erased_and_one_after_says_it_was()
    {
        var plan = MystiqueUpload.Plan([new(Jpeg(100), 0)], DateTime.Now);
        var early = new Wire(failAt: 3); var r = MystiqueUpload.Run(plan, early, _ => { });
        Assert.False(r.Done); Assert.False(r.Erased); Assert.DoesNotContain(MystiqueUpload.Erase, early.Asked); Assert.Equal(0, early.Written);
        var late = new Wire(failAt: 14); r = MystiqueUpload.Run(plan, late, _ => { });   // the "begin" after the erase
        Assert.False(r.Done); Assert.True(r.Erased); Assert.Equal(0, late.Written);
    }

    [Fact] public void A_whole_upload_reports_each_frame_once()
    {
        var frames = new List<int>(); var wire = new Wire();
        var r = MystiqueUpload.Run(MystiqueUpload.Plan([new(Jpeg(100), 50), new(Jpeg(100), 50)], DateTime.Now), wire, _ => { }, frames.Add);
        Assert.True(r.Done); Assert.Null(r.Error); Assert.Equal(new[] { 0, 1 }, frames); Assert.Equal(7, wire.Written);
    }

    private static byte[] Marked(byte sof, int w, int h) => [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, .. "JFIF\0"u8, 1, 1, 0, 0, 1, 0, 1, 0, 0, 0xFF, sof, 0, 11, 8, (byte)(h >> 8), (byte)h, (byte)(w >> 8), (byte)w, 1, 1, 0x11, 0];

    [Fact] public void Only_a_baseline_jfif_picture_of_the_screens_size_passes()
    {
        Assert.Null(ScreenJpeg.Problem(Marked(0xC0, 480, 640), 480, 640));
        Assert.NotNull(ScreenJpeg.Problem(Marked(0xC2, 480, 640), 480, 640));
        Assert.NotNull(ScreenJpeg.Problem(Marked(0xC0, 640, 480), 480, 640));
        Assert.NotNull(ScreenJpeg.Problem(Jpeg(100), 480, 640));
    }
}
