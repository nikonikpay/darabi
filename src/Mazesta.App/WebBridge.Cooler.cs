using System.IO; using Mazesta.Core.Cooler; using Mazesta.Desktop.Localization; using Mazesta.Hardware.Cooler; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>
    /// The screen test of a cooler with a display (today DeepCool's MYSTIQUE): the maker's program is closed, the picture is turned and made bright and dim (see
    /// <see cref="ScreenTest"/>), and the program is started again, which puts its own settings back. Nothing is kept, uploaded or erased.
    /// </summary>
    private void RegisterCooler()
    {
        var stop = new CancellationTokenSource(); Task<object?>? running = null;
        Method("cooler.state", _ => new { found = MystiqueDevice.Find() is not null, busy = running is { IsCompleted: false } });
        MethodAsync("cooler.test", async _ =>
        {
            if (running is { IsCompleted: false }) throw new InvalidOperationException(Loc.Get("Cooler_Busy"));
            running = Task.Run(() => TestScreen(stop.Token));
            return await running;
        });
        // closing the app mid-test: the screen is put back and the maker's program started before the process goes
        _cleanup.Add(() => { stop.Cancel(); try { running?.Wait(TimeSpan.FromSeconds(10)); } catch (AggregateException) { } });
    }

    private async Task<object?> TestScreen(CancellationToken ct)
    {
        var path = MystiqueDevice.Find() ?? throw new InvalidOperationException(Loc.Get("Cooler_NotFound"));
        string? maker = MakerApp.Running(); bool makerBack = false; ScreenTestResult result;
        try
        {
            if (maker is not null && !MakerApp.Stop(TimeSpan.FromSeconds(8))) throw new InvalidOperationException(Loc.Get("Cooler_MakerStays"));
            using var screen = await OpenScreen(path, ct).ConfigureAwait(false);
            result = await ScreenTest.RunAsync(screen, Task.Delay, (what, value) => Push("cooler", new { what, value = what == "turn" ? value * 90 : value }), ct).ConfigureAwait(false);
        }
        finally
        {
            if (maker is not null && MakerApp.Running() is null) { makerBack = MakerApp.Start(maker); if (!makerBack) _log.LogWarning("Cooler screen: {Maker} could not be started again", maker); }
        }
        _log.LogInformation("Cooler screen test: turns confirmed {Confirmed}, brightness sent {Light}, restored {Restored}, maker {Maker}, error {Error}",
            string.Join(",", result.Rotations.Select(r => $"{r.Rotation * 90}:{r.Confirmed}")), result.BrightnessSent, result.Restored, maker is null ? "absent" : makerBack ? "restarted" : "not restarted", result.Error ?? "none");
        return new
        {
            turns = result.Rotations.Select(r => new { degrees = r.Rotation * 90, confirmed = r.Confirmed }), light = result.BrightnessSent, restored = result.Restored,
            error = result.Error is null ? null : Loc.Get("Cooler_Broke"), maker = maker is null ? "absent" : makerBack ? "back" : "failed",
        };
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
