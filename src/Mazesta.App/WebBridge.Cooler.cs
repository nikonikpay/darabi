using System.IO; using System.Text.Json; using Mazesta.Core.Cooler; using Mazesta.Desktop.Localization; using Mazesta.Desktop.Services; using Mazesta.Hardware.Cooler; using Mazesta.Core.Gaming; using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>
    /// The screen of a cooler that has one (DeepCool's MYSTIQUE; ASUS's Ryujin II and III, see <see cref="RyujinUpload"/>). For each thing done to it the maker's program is closed (and started again, after an upload only when asked): a test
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
            bool mystique = MystiqueDevice.Find() is not null; var ryujin = mystique ? null : RyujinDevice.Find()?.Model;
            var s = ryujin?.Info ?? MystiqueProtocol.Screen;
            return new
            {
                found = mystique || ryujin is not null, busy = running is { IsCompleted: false }, name = s.Name, width = s.Width, height = s.Height, maxFrames = s.MaxFrames,
                maker = ryujin is null ? "deepcool" : "asus", picture = ryujin is not { Screen: RyujinScreen.None }, ownPlace = ryujin is { Screen: RyujinScreen.Third },
                light = ryujin is { Screen: RyujinScreen.Third },   // on the second generation the message was only seen, never tried
            };
        });
        MethodAsync("cooler.light", p => { int? percent = p.ValueKind == JsonValueKind.Object && p.TryGetProperty("percent", out var v) ? Math.Clamp(v.GetInt32(), 0, 100) : null; return Alone(() => Task.FromResult(RyujinLight(percent))); });
        MethodAsync("cooler.test", _ => Alone(() => TestScreen(stop.Token)));
        MethodAsync("cooler.upload", p =>
        {
            if (Ryujin() is { } r) { var own = CoolerFrames(p, r.Model.Info); return Alone(() => Task.FromResult(SendToRyujin(r, own))); }
            var frames = CoolerFrames(p, MystiqueProtocol.Screen); bool reopen = Bool(p, "reopen");   // read now: the message is gone once this method returns
            return Alone(() => SendToScreen(MystiqueUpload.Plan(frames, DateTime.Now), frames.Count, reopen));
        });
        MethodAsync("cooler.clear", _ => Ryujin() is { } r ? Alone(() => Task.FromResult(SendToRyujin(r, []))) : Alone(() => SendToScreen(MystiqueUpload.ClearPlan(), 0, true)));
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

    /// <summary>The Ryujin plugged in, when no MYSTIQUE is.</summary>
    private static (RyujinModel Model, string Path)? Ryujin() => MystiqueDevice.Find() is null ? RyujinDevice.Find() : null;

    /// <summary>A still goes as a JPEG, an animation as a GIF; no frames takes the stored file off. ASUS's services are stopped meanwhile and always started again: they drive the pump.</summary>
    private object? SendToRyujin((RyujinModel Model, string Path) found, IReadOnlyList<ScreenFrame> frames)
    {
        if (found.Model.Screen == RyujinScreen.None) throw new InvalidOperationException(Loc.Get("Cooler_NoPicture"));
        var clock = System.Diagnostics.Stopwatch.StartNew(); bool gif = frames.Count > 1;
        byte[] file = gif ? CoolerPicture.Gif(frames, found.Model.Info, RyujinProtocol.MaxFile) : frames.Count == 1 ? frames[0].Jpeg : [];
        var asus = new ArmouryCrate(_sp.GetRequiredService<IServiceControl>()); var stopped = asus.Stop() ?? throw new InvalidOperationException(Loc.Get("Cooler_MakerStays"));
        UploadResult result; bool back = false;
        try
        {
            using var cooler = OpenRyujin(found); if (file.Length > 0) cooler.OpenBulk();
            var upload = new RyujinUpload(found.Model, cooler, Thread.Sleep);
            result = file.Length == 0 ? upload.Clear() : upload.Send(file, gif, percent => Push("cooler", new { what = "percent", value = percent }));
        }
        catch (IOException e) { _log.LogWarning("Cooler screen: {Message}", e.Message); throw new InvalidOperationException(Loc.Get("Cooler_OpenFailed")); }
        finally { back = asus.Start(stopped); if (!back) _log.LogWarning("Cooler screen: an ASUS service could not be started again"); }
        _log.LogInformation("Cooler screen {What} on {Model}: {Frames} frame(s), {Bytes} bytes in {Seconds:0.0} s, done {Done}, erased {Erased}, trouble {Trouble}, error {Error}",
            file.Length == 0 ? "clear" : "upload", found.Model.Name, frames.Count, file.Length, clock.Elapsed.TotalSeconds, result.Done, result.Erased, result.Trouble, result.Error ?? "none");
        return new { done = result.Done, erased = result.Erased, error = RyujinError(result), maker = stopped.Count == 0 ? "absent" : back ? "back" : "failed", seconds = Math.Round(clock.Elapsed.TotalSeconds, 1) };
    }

    private static string? RyujinError(UploadResult r) => r.Done ? null : r.Trouble switch
    {
        ScreenTrouble.Stuck => Loc.Get("Cooler_Stuck"), ScreenTrouble.Full => Loc.Get("Cooler_Full"), ScreenTrouble.Firmware => Loc.Format("Cooler_Firmware", r.Error ?? ""),
        _ => Loc.Get(r.Erased ? "Cooler_Send_BrokeErased" : "Cooler_Send_Broke"),
    };

    /// <summary>Reads the screen's brightness, or sets it. One message each way, so ASUS's program is left running.</summary>
    private object? RyujinLight(int? percent)
    {
        if (Ryujin() is not { Model.Screen: RyujinScreen.Third } found) throw new InvalidOperationException(Loc.Get("Cooler_NotFound"));
        using var cooler = OpenRyujin(found); var screen = new RyujinUpload(found.Model, cooler, Thread.Sleep);
        if (percent is not { } wanted) return new { percent = screen.Brightness(), error = (string?)null };
        var result = screen.SetBrightness(wanted);
        if (!result.Done) _log.LogWarning("Cooler screen brightness {Percent}: {Error}", wanted, result.Error);
        return new { percent = result.Done ? wanted : screen.Brightness(), error = result.Done ? null : result.Trouble == ScreenTrouble.Firmware ? RyujinError(result) : Loc.Get("Cooler_Light_Broke") };
    }

    private RyujinDevice OpenRyujin((RyujinModel Model, string Path) found)
    {
        try { return RyujinDevice.Open(found.Model, found.Path); }
        catch (IOException e) { _log.LogWarning("Cooler screen: {Message}", e.Message); throw new InvalidOperationException(Loc.Get("Cooler_OpenFailed")); }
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
