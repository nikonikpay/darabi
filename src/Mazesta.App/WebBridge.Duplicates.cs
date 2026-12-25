using System.IO; using Mazesta.Desktop.Localization; using Mazesta.Diagnostics.Windows; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>The duplicate-files box of the Windows tools page. The page only ticks files of the last search; what may go is decided again here (see <see cref="DuplicateFinder.Remove"/>).</summary>
    private void RegisterDuplicates()
    {
        const int Shown = 300;
        bool running = false; string step = ""; double part = 0; DuplicateScan? last = null; CancellationTokenSource? cts = null;
        object State() => new
        {
            running, step, part, done = last is not null, seen = last?.FilesSeen ?? 0, unreadable = last?.Unreadable ?? 0, total = last?.Groups.Count ?? 0, wasted = last?.Groups.Sum(g => g.Wasted) ?? 0,
            groups = running ? null : last?.Groups.Take(Shown).Select(g => new { size = g.Size, files = g.Files.Select(f => new { path = f.Path, date = f.Modified.ToString("yyyy/MM/dd", Loc.Culture) }) }),
        };
        void Tell() => PushSoon("dup", State);
        Method("dup.state", _ => State());
        Method("dup.find", p =>
        {
            if (running) throw new InvalidOperationException(Loc.Get("Tools_Working"));
            var roots = Picked(p); long atLeast = long.TryParse(Str(p, "min"), out long m) ? m : 1 << 20;
            running = true; last = null; step = "list"; part = 0; cts = new(); var ct = cts.Token; Tell();
            var told = new Progress<(string S, double P)>(x => { if (!running) return; (step, part) = x; Tell(); });
            async void Run()
            {
                try { last = await Task.Run(() => DuplicateFinder.Find(roots, atLeast, told, ct)).ConfigureAwait(true); _log.LogInformation("Duplicates: {Groups} groups among {Files} files", last.Groups.Count, last.FilesSeen); }
                catch (OperationCanceledException) { }
                finally { running = false; cts.Dispose(); cts = null; Tell(); }
            }
            Run(); return State();
        });
        Method("dup.cancel", _ => { cts?.Cancel(); return State(); });
        MethodAsync("dup.remove", async p =>
        {
            if (running || last is not { } scan) throw new InvalidOperationException(Loc.Get("Tools_Working"));
            var chosen = p.TryGetProperty("paths", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.Array ? a.EnumerateArray().Select(x => x.GetString() ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
            var r = await Task.Run(() => DuplicateFinder.Remove(scan.Groups, chosen)).ConfigureAwait(true); var gone = r.Removed.ToHashSet(StringComparer.OrdinalIgnoreCase);
            long freed = scan.Groups.Sum(g => g.Size * g.Files.Count(f => gone.Contains(f.Path)));
            last = scan with { Groups = [.. scan.Groups.Select(g => g with { Files = [.. g.Files.Where(f => !gone.Contains(f.Path))] }).Where(g => g.Files.Count > 1)] };
            _log.LogInformation("Duplicates: {Count} files to the recycle bin, {Left} left", r.Removed.Count, r.Left.Count);
            return new { removed = r.Removed.Count, freed, left = r.Left.Select(l => new { path = l.Path, why = l.Why }), state = State() };
        });
        Method("dup.show", p =>
        {
            string path = Str(p, "path");
            if (last?.Groups.Any(g => g.Files.Any(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) == true) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false })?.Dispose();
            return null;
        });
        _cleanup.Add(() => cts?.Cancel());
    }
}
