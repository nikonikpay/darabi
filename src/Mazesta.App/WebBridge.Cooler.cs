using System.IO; using System.Text.Json; using Mazesta.Core.Cooler; using Mazesta.Desktop.Localization; using Mazesta.Desktop.Services; using Mazesta.Hardware.Cooler; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>
    /// The screen of a cooler that has one (today DeepCool's MYSTIQUE). For each thing done to it the maker's program is closed (and started again, after an upload only when asked): a test
    /// that turns the picture and makes it bright and dim (see <see cref="ScreenTest"/>), putting a picture or an animation on it, which replaces what is
    /// stored there, and taking that off again (see <see cref="MystiqueUpload"/>).
    /// </summary>
    private void RegisterCooler()
    {
        var stop = new CancellationTokenSource(); Task<object?>? running = null;
        async Task<object?> Alone(Func<Task<object?>> work)
        {
            if (running is { IsCompleted: false }) throw new InvalidOperationException(Loc.Get("Cooler_Busy"));
            running = Task.Run(work);
            return await running;
        }
        Method("cooler.state", _ =>
        {
            var s = MystiqueProtocol.Screen;
            return new { found = MystiqueDevice.Find() is not null, busy = running is { IsCompleted: false }, name = s.Name, width = s.Width, height = s.Height, maxFrames = s.MaxFrames };
        });
        MethodAsync("cooler.test", _ => Alone(() => TestScreen(stop.Token)));
        MethodAsync("cooler.upload", p =>
        {
            var frames = CoolerFrames(p, MystiqueProtocol.Screen); bool reopen = Bool(p, "reopen");   // read now: the message is gone once this method returns
            return Alone(() => SendToScreen(MystiqueUpload.Plan(frames, DateTime.Now), frames.Count, reopen));
        });
        MethodAsync("cooler.clear", _ => Alone(() => SendToScreen(MystiqueUpload.ClearPlan(), 0, true)));
        // closing the app mid-way: a test is cut short and the screen put back; an upload is let finish (a picture cut off halfway is worse), then the maker's program is started
        _cleanup.Add(() => { stop.Cancel(); try { running?.Wait(TimeSpan.FromSeconds(90)); } catch (AggregateException) { } });
    }

    /// <summary>The page's frames, each checked and written as the screen reads them, before anything is closed or erased.</summary>
    private static List<ScreenFrame> CoolerFrames(JsonElement p, CoolerScreenInfo screen)
    {
        if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("frames", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() is var n && (n < 1 || n > screen.MaxFrames))
            throw new InvalidOperationException(Loc.Format("Cooler_Frames_Count", screen.MaxFrames));
        try
        {
            return [.. list.EnumerateArray().Select(f => new ScreenFrame(CoolerPicture.Jpeg(f.GetProperty("data").GetBytesFromBase64(), screen), f.GetProperty("delay").GetInt32()))];
        }
        catch (Exception e) when (e is InvalidDataException or FormatException or KeyNotFoundException or InvalidOperationException) { throw new InvalidOperationException(Loc.Get("Cooler_Frames_Bad")); }
    }

    /// <summary>Does <paramref name="work"/> with the cooler while the maker's program is closed, and starts that program again unless told not to: on
    /// starting it draws its own saved screen, which can cover a picture just sent.</summary>
    private async Task<(T Result, string Maker)> WithScreen<T>(Func<MystiqueDevice, Task<T>> work, bool reopen, CancellationToken ct)
    {
        var path = MystiqueDevice.Find() ?? throw new InvalidOperationException(Loc.Get("Cooler_NotFound"));
        string? maker = MakerApp.Running(); bool makerBack = false, done = false; T result;
        try
        {
            if (maker is not null && !MakerApp.Stop(TimeSpan.FromSeconds(8))) throw new InvalidOperationException(Loc.Get("Cooler_MakerStays"));
            using var screen = await OpenScreen(path, ct).ConfigureAwait(false);
            result = await work(screen).ConfigureAwait(false); done = true;
        }
        finally
        {
            // work that broke off leaves nothing to keep: the maker's program comes back whatever was asked
            if ((reopen || !done) && maker is not null && MakerApp.Running() is null) { makerBack = MakerApp.Start(maker); if (!makerBack) _log.LogWarning("Cooler screen: {Maker} could not be started again", maker); }
        }
        return (result, maker is null ? "absent" : !reopen ? "closed" : makerBack ? "back" : "failed");
    }

    private async Task<object?> TestScreen(CancellationToken ct)
    {
        var (result, maker) = await WithScreen(screen => ScreenTest.RunAsync(screen, Task.Delay, (what, value) => Push("cooler", new { what, value = what == "turn" ? value * 90 : value }), ct), true, ct).ConfigureAwait(false);
        _log.LogInformation("Cooler screen test: turns confirmed {Confirmed}, brightness sent {Light}, restored {Restored}, maker {Maker}, error {Error}",
            string.Join(",", result.Rotations.Select(r => $"{r.Rotation * 90}:{r.Confirmed}")), result.BrightnessSent, result.Restored, maker, result.Error ?? "none");
        return new
        {
            turns = result.Rotations.Select(r => new { degrees = r.Rotation * 90, confirmed = r.Confirmed }), light = result.BrightnessSent, restored = result.Restored,
            error = result.Error is null ? null : Loc.Get("Cooler_Broke"), maker,
        };
    }

    private async Task<object?> SendToScreen(IReadOnlyList<UploadStep> plan, int frames, bool reopen)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var (result, maker) = await WithScreen(screen => Task.FromResult(MystiqueUpload.Run(plan, screen, Thread.Sleep, i => Push("cooler", new { what = "frame", value = i + 1, total = frames }))), reopen, CancellationToken.None).ConfigureAwait(false);
        _log.LogInformation("Cooler screen {What}: {Frames} frame(s), {Bytes} bytes in {Seconds:0.0} s, done {Done}, erased {Erased}, maker {Maker}, error {Error}",
            frames == 0 ? "clear" : "upload", frames, plan.Where(s => !s.Command).Sum(s => s.Bytes.Length), clock.Elapsed.TotalSeconds, result.Done, result.Erased, maker, result.Error ?? "none");
        return new { done = result.Done, erased = result.Erased, error = result.Done ? null : Loc.Get(result.Erased ? "Cooler_Send_BrokeErased" : "Cooler_Send_Broke"), maker, seconds = Math.Round(clock.Elapsed.TotalSeconds, 1) };
    }

    /// <summary>The maker's program has just been closed: Windows can take a moment to let the cooler go.</summary>
    private async Task<MystiqueDevice> OpenScreen(string path, CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { return MystiqueDevice.Open(path); }
            catch (IOException e) when (attempt >= 10) { _log.LogWarning("Cooler screen: {Message}", e.Message); throw new InvalidOperationException(Loc.Get("Cooler_OpenFailed")); }
            catch (IOException) { await Task.Delay(300, ct).ConfigureAwait(false); }
        }
    }
}
