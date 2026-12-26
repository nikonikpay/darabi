using System.IO; using Mazesta.Core.Crashes; using Mazesta.Desktop.Localization; using Mazesta.Diagnostics.Crashes;
using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>
    /// The blue screens Windows kept a record of, for the Windows tools page and the assistant: each with its stop code, Microsoft's name for
    /// it, its four parameters and what they say, and the usual causes of that code, most likely first. The causes are the reference's, not a
    /// finding about this computer: the page words them as "likely" and says what to check. Read on request only.
    /// </summary>
    private void RegisterCrashes()
    {
        MethodAsync("crashes.read", async _ => CrashRows(await Task.Run(CrashReader.Read).ConfigureAwait(true), 50));
        // "Test the hardware this code points at": the tests are ticked and run on the Tests page's own queue, and its selection is put back after.
        Method("crashes.test", p =>
        {
            var info = BugCheckCatalog.Find(Convert.ToUInt32(Str(p, "code"), 16));
            var ids = CrashTests.For(info?.Causes ?? []);
            if (ids.Count == 0 || _benchVm?.IsRunning == true) return false;
            var run = RunChosenTests([.. ids.Select(id => CheckupTests.FirstOrDefault(x => x.Id == id) is { Id: not null } known ? known : (id, 0, Array.Empty<(string, string)>()))], checkup: false);
            _log.LogInformation("Blue screen {Code}: hardware tests asked: {Tests}", Str(p, "code"), string.Join(", ", ids));
            return !run.IsCompleted || run.Result;
        });
    }

    private object CrashRows(CrashHistory h, int limit)
    {
        static string When(DateTimeOffset at) => at.ToLocalTime().ToString("yyyy/MM/dd HH:mm", Loc.Culture);
        return new
        {
            total = h.Crashes.Count, dumpFiles = h.DumpFiles, dumpsReadable = h.DumpsReadable, logReadable = h.LogReadable, logSince = h.LogSince is { } s ? When(s) : null,
            crashes = h.Crashes.Take(limit).Select(c =>
            {
                var info = BugCheckCatalog.Find(c.Code);
                return new
                {
                    at = When(c.At), atIsRestart = c.AtIsRestart, code = $"0x{c.Code:X8}", name = info?.Name,
                    parameters = c.Parameters?.Select(p => $"0x{p:X}"), parametersMean = BugCheckCatalog.ParametersKey(c.Code) is { } key ? Loc.Get(key) : null,
                    notes = BugCheckCatalog.Notes(c.Code, c.Parameters).Select(Loc.Get),
                    causes = (info?.Causes ?? []).Select(x => new { id = x.ToString(), title = Loc.Get($"Bsod_Cause_{x}"), check = Loc.Get($"Bsod_Cause_{x}_Check") }),
                    // Only the tests this computer can run, under their own names: what the button will tick.
                    tests = CrashTests.For(info?.Causes ?? []).Select(id => _testVm?.Rows.FirstOrDefault(r => r.Definition.Id.Value == id && r.IsAvailable))
                        .Where(r => r is not null).Select(r => Loc.Get(r!.Definition.NameKey)),
                    dump = c.DumpFile is { } f ? Path.GetFileName(f) : null, uptimeMinutes = c.Uptime is { } up ? Math.Round(up.TotalMinutes) : (double?)null,
                };
            }),
            powerLosses = h.PowerLosses.Count, lastPowerLoss = h.PowerLosses.Count > 0 ? When(h.PowerLosses[0].At) : null,
            powerLossTimes = h.PowerLosses.Take(10).Select(l => When(l.At)),
        };
    }
}
