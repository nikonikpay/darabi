using Xunit;
using Mazesta.Core.Cooler;
namespace Mazesta.Core.Tests;

public class CoolerScreenTests
{
    /// <summary>A cooler as the real one answered: the rotation reported is the last one set, unless it is told not to turn.</summary>
    private sealed class Fake : ICoolerScreen
    {
        public readonly List<ScreenSetting> Sent = []; public int? Turned = 0; public bool Obeys = true; public int FailAt = -1;
        public void Apply(ScreenSetting s) { if (Sent.Count == FailAt) { FailAt = -1; throw new IOException("gone"); } Sent.Add(s); if (Obeys) Turned = s.Rotation; }
        public int? ReadRotation() => Turned;
    }
    private static Task<ScreenTestResult> Run(Fake f, CancellationToken ct = default, Action<string, int>? step = null) => ScreenTest.RunAsync(f, (_, c) => { c.ThrowIfCancellationRequested(); return Task.CompletedTask; }, step, ct);

    [Fact] public void A_message_is_48_bytes_with_its_command_payload_mark_and_sum()
    {
        var p = MystiqueProtocol.DisplayRequest(new(false, 2, 30));
        Assert.Equal(48, p.Length); Assert.Equal(new byte[] { 0xAA, 0x2E, 0x02, 0x01, 0x00, 0x02, 0x00, 0x1E }, p[..8]); Assert.All(p[8..42], b => Assert.Equal(0, b));
        Assert.Equal("HIDC"u8.ToArray(), p[42..46]); Assert.Equal(p[..46].Sum(b => b), p[46] | p[47] << 8);
        Assert.Equal(new byte[] { 0xAA, 0x2E, 0x10, 0x00 }, MystiqueProtocol.StatusRequest()[..4]);
    }

    [Fact] public void A_blank_screen_or_an_unknown_turn_is_never_sent()
    {
        foreach (var bad in new[] { new ScreenSetting(false, 0, 0), new(false, 0, 9), new(false, 0, 101), new(false, 4, 50), new(false, -1, 50) })
            Assert.Throws<ArgumentOutOfRangeException>(() => MystiqueProtocol.DisplayRequest(bad));
    }

    [Fact] public void The_rotation_is_read_from_a_status_reply_only()
    {
        byte[] status = [0x55, 0x2E, 0x10, 0x00, 0x02, 0xFF, 0, 0], ack = [0x55, 0x2E, 0x02, 0x00, 0x00, 0x00, 0, 0];
        Assert.Equal(2, MystiqueProtocol.Rotation(status)); Assert.Null(MystiqueProtocol.Rotation(ack)); Assert.Null(MystiqueProtocol.Rotation(status.AsSpan(0, 4)));
        Assert.True(MystiqueProtocol.IsReply(ack, 0x02)); Assert.False(MystiqueProtocol.IsReply(ack, 0x10)); Assert.False(MystiqueProtocol.IsReply(MystiqueProtocol.StatusRequest(), 0x10));
    }

    [Fact] public async Task Every_turn_is_checked_and_the_screen_ends_as_it_was_turned()
    {
        var f = new Fake { Turned = 3 }; var r = await Run(f);
        Assert.Equal([0, 1, 2, 3], r.Rotations.Select(x => x.Rotation)); Assert.All(r.Rotations, x => Assert.True(x.Confirmed));
        Assert.True(r.BrightnessSent); Assert.True(r.Restored); Assert.Null(r.Error); Assert.Equal(new ScreenSetting(false, 3, ScreenTest.RestingBrightness), f.Sent[^1]);
        Assert.All(f.Sent, s => Assert.InRange(s.Brightness, ScreenSetting.Dimmest, ScreenSetting.Brightest));
    }

    [Fact] public async Task A_cooler_that_does_not_turn_is_not_reported_as_confirmed()
    {
        var r = await Run(new Fake { Obeys = false });
        Assert.Equal([false, false, false, true], r.Rotations.Select(x => x.Confirmed));   // the last turn asked for is the one it already shows
    }

    [Fact] public async Task A_silent_cooler_is_sent_nothing()
    {
        var f = new Fake { Turned = null }; var r = await Run(f);
        Assert.Empty(f.Sent); Assert.Empty(r.Rotations); Assert.False(r.BrightnessSent); Assert.NotNull(r.Error);
    }

    [Fact] public async Task A_failure_or_a_cancel_midway_still_puts_the_screen_back()
    {
        var broken = new Fake { FailAt = 5 }; var r = await Run(broken);
        Assert.False(r.BrightnessSent); Assert.True(r.Restored); Assert.Equal("gone", r.Error); Assert.Equal(new ScreenSetting(false, 0, ScreenTest.RestingBrightness), broken.Sent[^1]);
        var f = new Fake(); using var cancel = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(f, cancel.Token, (_, _) => cancel.Cancel()));
        Assert.Equal(new ScreenSetting(false, 0, ScreenTest.RestingBrightness), f.Sent[^1]);
    }
}
