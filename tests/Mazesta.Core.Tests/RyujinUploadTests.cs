using System.Text; using Xunit; using Mazesta.Core.Cooler;
namespace Mazesta.Core.Tests;

/// <summary>The messages of the ASUS coolers and the order of an upload, against a stand-in that answers as the published captures (and, for the Strix, the cooler
/// we have) do. Not a check on a real cooler.</summary>
public class RyujinUploadTests
{
    private static readonly RyujinModel Second = RyujinProtocol.Models.Single(m => m.ProductId == 0x1988), Third = RyujinProtocol.Models.Single(m => m.ProductId == 0x1AA2),
        Strix = RyujinProtocol.Models.Single(m => m.ProductId == 0x1B4F);

    private sealed class Cooler(RyujinModel model) : IRyujinWire
    {
        public readonly List<byte[]> Sent = []; public readonly List<byte> Stored = []; public readonly Queue<byte[]> Out = new();
        public string Firmware = model.Firmware + "-0108"; public bool EventFirst, LoseFirstBegin; public byte NotReady; public int SilentPiece = -1; public uint FreeKb = 20000, Used; public int Pieces;
        public byte Light = 40, Held;
        public string Codes => string.Join(' ', Sent.Select(s => Convert.ToHexString(s, 1, s[1] == 0x73 ? 2 : 1)));

        private static byte[] R(params byte[] b) { var r = new byte[65]; b.CopyTo(r, 0); return r; }
        public byte[]? Read(TimeSpan wait) => Out.TryDequeue(out var r) ? r : null;
        public void Bulk(byte[] chunk) { Assert.Equal(4096, chunk.Length); Stored.AddRange(chunk); if (Pieces++ != SilentPiece) Out.Enqueue(R(0xEE, 0x14)); }
        public void Send(byte[] m)
        {
            Assert.Equal(65, m.Length); Assert.Equal(0xEC, m[0]); Sent.Add(m);
            byte[] answer = R(0xEC, (byte)(m[1] & 0x7F)); byte[]? happened = null;
            if (model.Screen == RyujinScreen.Strix && m[1] is 0xDC or 0x5C or 0xF1)
            {
                if (m[1] == 0xDC) answer[5] = answer[9] = answer[15] = Light;
                if (m[1] == 0x5C) { Assert.Equal(m[5], m[9]); Assert.Equal(m[5], m[15]); Light = m[5]; }
                if (m[1] == 0xF1) { BitConverter.GetBytes(FreeKb).CopyTo(answer, 8); BitConverter.GetBytes(Used).CopyTo(answer, 13); BitConverter.GetBytes(Used).CopyTo(answer, 18); }
                Out.Enqueue(answer); return;
            }
            switch (m[1])
            {
                case 0x82: Encoding.ASCII.GetBytes(Firmware).CopyTo(answer, 3); break;
                case 0xDC: answer[7] = Light; answer[9] = 0x55; break;
                case 0x5C: Light = m[7]; Assert.Equal(1, m[2]); Assert.Equal(0x55, m[9]); break;
                case 0x71: happened = R(0xEE, 0x12); break;
                case 0xF1 when model.Screen == RyujinScreen.Third: BitConverter.GetBytes(FreeKb).CopyTo(answer, 8); BitConverter.GetBytes(Used).CopyTo(answer, 18); BitConverter.GetBytes(Used).CopyTo(answer, 23); break;
                case 0xF1: answer[4] = 0xA8; answer[15] = answer[17] = (byte)Used; break;
                case 0x7F: answer[4] = 0x10; break;
                case 0x73 when m[2] == 1 && LoseFirstBegin: LoseFirstBegin = false; return;
                case 0x73: happened = R(0xEE, 0x13, m[2] == 1 ? NotReady : m[2] == 3 ? Held : (byte)0, m[2]); break;
            }
            if (EventFirst && happened is not null) { Out.Enqueue(happened); Out.Enqueue(answer); return; }
            if (m[1] != 0x73) Out.Enqueue(answer);   // the plain answer to 73 is the one that is often missing
            if (happened is not null) Out.Enqueue(happened);
        }
    }

    private static RyujinUpload On(RyujinModel m, Cooler c) => new(m, c, _ => { });
    private static byte[] File(int length) => [.. Enumerable.Range(0, length).Select(i => (byte)(i * 7 + 1))];

    [Theory, InlineData(false), InlineData(true)] public void An_animation_is_stored_in_our_own_place_then_shown(bool eventFirst)
    {
        var c = new Cooler(Third) { EventFirst = eventFirst }; var seen = new List<int>(); var file = File(9000);
        var r = On(Third, c).Send(file, true, seen.Add);
        Assert.True(r.Done, r.Error); Assert.Equal("82 51 71 F1 72 7301 7F 73FF 5D 51", c.Codes);
        Assert.Equal(3 * 4096, c.Stored.Count); Assert.Equal(file, c.Stored.Take(9000)); Assert.All(c.Stored.Skip(9000), b => Assert.Equal(0, b));
        Assert.Equal(new byte[] { 0xEC, 0x72, 1, 2, 15 }, c.Sent[4][..5]); Assert.Equal(new byte[] { 0xEC, 0x7F, 2, 0x28, 0x23, 0, 0 }, c.Sent[6][..7]);
        Assert.Equal(new byte[] { 0xEC, 0x5D, 0, 1, 0x10, 1, 15, 5 }, c.Sent[^2][..8]); Assert.Equal(new byte[] { 0xEC, 0x51, 0x10, 1, 15 }, c.Sent[^1][..5]);
        Assert.Equal(new[] { 33, 66, 100 }, seen);
    }

    [Fact] public void A_still_is_a_background_with_empty_lines_on_the_third_and_a_picture_on_the_second()
    {
        var third = RyujinProtocol.Show(Third, false);
        Assert.Equal(new byte[] { 0xEC, 0x60, 0, 1, 0x10, 15 }, third[0][..6]);
        Assert.Equal(new byte[] { 0x17, 0x3F, 0x67, 0x8F, 0xB7, 0xDF }, third.Skip(1).Take(6).Select(m => m[13]));
        Assert.Equal(new byte[] { 0xEC, 0x60, 0, 2, 5, 3, 0, 0xFF, 0xFF, 0xFF, 0xFF, 8, 0, 0xDF }, third[6][..14]);
        Assert.Equal(new byte[] { 0xEC, 0x5D, 0, 1, 4, 0, 15, 5 }, third[7][..8]); Assert.Equal(new byte[] { 0xEC, 0x51, 0x1F }, third[8][..3]);
        Assert.Equal(new byte[] { 0xEC, 0x5D, 0, 1, 0x11, 1, 1, 5 }, RyujinProtocol.Show(Second, false)[0][..8]);
    }

    [Fact] public void The_second_generation_deletes_its_place_first()
    {
        var c = new Cooler(Second); Assert.True(On(Second, c).Send(File(100), false).Done);
        Assert.Equal("82 51 71 F1 72 7303 71 F1 72 7301 7F 73FF 5D 51", c.Codes); Assert.Equal(0x21, c.Sent[1][2]); Assert.Equal(1, c.Sent[4][4]);
    }

    [Fact] public void Another_firmware_is_sent_nothing_but_the_question()
    {
        var c = new Cooler(Third) { Firmware = "AURJ3-S5F9-0104" }; var r = On(Third, c).Send(File(10), true);
        Assert.False(r.Done || r.Erased); Assert.Equal(ScreenTrouble.Firmware, r.Trouble); Assert.Equal("82", c.Codes);
    }

    [Fact] public void A_model_without_known_messages_is_sent_nothing()
    {
        var none = RyujinProtocol.Models.First(m => m.Screen == RyujinScreen.None); var c = new Cooler(none);
        Assert.Throws<InvalidOperationException>(() => On(none, c).Send(File(10), true)); Assert.Empty(c.Sent);
    }

    [Fact] public void A_place_that_is_not_ready_is_asked_once_and_left()
    {
        var c = new Cooler(Third) { NotReady = 0x10 }; var r = On(Third, c).Send(File(10), true);
        Assert.Equal(ScreenTrouble.Stuck, r.Trouble); Assert.Equal("82 51 71 F1 72 7301 73FF 51", c.Codes); Assert.Empty(c.Stored);
    }

    [Fact] public void A_begin_that_is_not_answered_is_closed_and_asked_once_more()
    {
        var c = new Cooler(Third) { LoseFirstBegin = true }; Assert.True(On(Third, c).Send(File(10), true).Done);
        Assert.Equal("82 51 71 F1 72 7301 73FF 7301 7F 73FF 5D 51", c.Codes);
    }

    [Fact] public void A_piece_that_is_not_confirmed_ends_the_upload_and_half_a_file_is_never_shown()
    {
        var c = new Cooler(Third) { SilentPiece = 1 }; var r = On(Third, c).Send(File(20000), true);
        Assert.False(r.Done); Assert.True(r.Erased); Assert.Equal(2, c.Pieces);
        Assert.EndsWith("7F 73FF 7303 51", c.Codes); Assert.Equal(0x14, c.Sent[^1][2]); Assert.DoesNotContain(c.Sent, m => m[1] == 0x5D);
    }

    [Fact] public void A_full_cooler_is_refused_before_anything_is_written()
    {
        var c = new Cooler(Third) { FreeKb = 5 }; var r = On(Third, c).Send(File(9000), true);
        Assert.Equal(ScreenTrouble.Full, r.Trouble); Assert.False(r.Erased); Assert.DoesNotContain(c.Sent, m => m[1] is 0x72 or 0x73);
    }

    [Fact] public void Removing_deletes_only_our_own_place()
    {
        var c = new Cooler(Third) { Used = 0x3FF }; Assert.True(On(Third, c).Clear().Done); Assert.DoesNotContain(c.Sent, m => m[1] == 0x72);
        c = new Cooler(Third) { Used = 0x83FF }; Assert.True(On(Third, c).Clear().Done);
        Assert.Equal(new[] { (1, 15), (2, 15) }, c.Sent.Where(m => m[1] == 0x72).Select(m => ((int)m[3], (int)m[4])));
    }

    [Fact] public void The_strix_is_sent_no_animation_and_takes_one_frame()
    {
        var c = new Cooler(Strix); var result = On(Strix, c).Send(File(9000), true);
        Assert.False(result.Done); Assert.False(result.Erased); Assert.Empty(c.Sent); Assert.Equal(1, Strix.Info.MaxFrames);
    }

    [Fact] public void A_still_goes_to_the_strix_and_is_shown_as_uploaded()
    {
        var c = new Cooler(Strix); Assert.True(On(Strix, c).Send(File(9000), false).Done);
        Assert.Equal("82 51 71 F1 72 7301 7F 73FF 5D 51", c.Codes);
        Assert.Equal(new byte[] { 0xEC, 0x72, 1, 1, 15 }, c.Sent[4][..5]);
    }

    [Fact] public void A_still_on_the_strix_is_a_stored_jpeg()
    {
        var shown = RyujinProtocol.Show(Strix, false);
        Assert.Equal(new byte[] { 0xEC, 0x5D, 0, 1, 0x11, 1, 15, 0, 0, 5 }, shown[0][..10]); Assert.Equal(new byte[] { 0xEC, 0x51, 0x11, 1, 15 }, shown[1][..5]);
        Assert.Equal(new byte[] { 0xEC, 0x72, 1, 1, 15 }, RyujinProtocol.Select(Strix, false)[..5]);
        Assert.Equal((480, 480), (Strix.Info.Width, Strix.Info.Height));
    }

    [Fact] public void The_strix_keeps_films_and_stills_apart_in_what_it_holds()
    {
        var c = new Cooler(Strix) { Used = 0x8000 }; Assert.True(On(Strix, c).Clear().Done);
        Assert.Equal(new[] { (1, 15), (0, 15) }, c.Sent.Where(m => m[1] == 0x72).Select(m => ((int)m[3], (int)m[4])));
    }

    [Fact] public void A_file_the_strix_still_holds_is_not_reported_as_removed()
    {
        var c = new Cooler(Strix) { Used = 0x8000, Held = 0x10 }; Assert.False(On(Strix, c).Clear().Done);
    }

    [Fact] public void The_strix_brightness_is_written_in_its_three_places()
    {
        var c = new Cooler(Strix) { Light = 30 }; Assert.Equal(30, On(Strix, c).Brightness()); Assert.True(On(Strix, c).SetBrightness(75).Done); Assert.Equal(75, c.Light);
    }

    [Fact] public void The_brightness_is_changed_and_read_back()
    {
        var c = new Cooler(Third); Assert.Equal(40, On(Third, c).Brightness()); Assert.True(On(Third, c).SetBrightness(75).Done); Assert.Equal(75, c.Light);
    }
}
