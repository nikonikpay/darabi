using System.Diagnostics; using System.IO; using Mazesta.Desktop.Localization; using Mazesta.Diagnostics; using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>The observation of the program's own exit (see <see cref="ExitWatch"/>): only ever on the user's own choice, only with nothing else running,
    /// and never by force - when the tray would keep the process alive the answer is "not tested".</summary>
    private void RegisterExitWatch()
    {
        string file = Path.Combine(_paths.SessionsDir, "exit-watch.json");
        IBreakEventSource Events() => _sp.GetService<IBreakEventSource>() ?? new WindowsBreakEventSource();
        object? Read()
        {
            if (ExitWatch.Load(file) is not { } o) return null;
            if (o.Status == ExitStatus.Pending && !ExitWatch.Alive(o.WatcherPid))
                try
                {
                    var source = Events();
                    var next = ExitWatch.Reconcile(o, source.BootTime, source.Since(o.UpdatedAt.AddSeconds(-15)), false);
                    if (next != o) ExitWatch.Save(file, o = next);
                }
                catch (Exception e) when (e is System.Diagnostics.Eventing.Reader.EventLogException or UnauthorizedAccessException or IOException) { _log.LogInformation("The exit record could not be judged yet: {Message}", e.Message); }
            return new
            {
                status = Loc.Get("Exit_Status_" + o.Status), kind = o.Status.ToString(), at = o.StartedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm", Loc.Culture),
                closed = o.ClosedAt?.ToLocalTime().ToString("HH:mm:ss", Loc.Culture), code = o.StopCode, note = o.Note,
            };
        }
        Method("exit.state", _ => new { last = Read(), minutes = ExitWatch.DefaultObserveSeconds / 60 });
        Method("exit.start", _ =>
        {
            if (_sp.GetRequiredService<WorkloadGate>().Holder is { } holder) return new { started = false, say = (string?)Loc.Get($"Workload_Busy_{holder}") };
            var record = ExitWatch.New(ExitWatch.DefaultObserveSeconds, DateTimeOffset.UtcNow, Events().BootTime);
            if (Program.StaysWithoutWindow)
            {
                ExitWatch.Save(file, record with { Status = ExitStatus.NotTested, Note = "the overlay or a fan profile keeps the program running with the tray, so the full exit was not tested" });
                return new { started = false, say = (string?)Loc.Get("Exit_Stays") };
            }
            ExitWatch.Save(file, record);
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add(ExitWatch.Argument); start.ArgumentList.Add(file);
            using (Process.Start(start)) { }
            _log.LogInformation("Exit observation {Run}: the program closes now and is watched for {Seconds} s", record.RunId, record.ObserveSeconds);
            Program.FullExit = true;   // no resting copy after this one
            _window.BeginInvoke(_window.Close);
            return new { started = true, say = (string?)null };
        });
    }
}
