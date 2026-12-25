using System.Globalization; using Mazesta.Core.Health; using Mazesta.Desktop.Composition; using Mazesta.Desktop.Localization; using Microsoft.Extensions.DependencyInjection;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>The trend page: each part's months (in the reader's calendar) and what the last one says against the first. Read only; the recording is <see cref="TrendRecorder"/>'s.</summary>
    private void RegisterTrend() => MethodAsync("trend.get", async _ =>
    {
        var recorder = Program.Trend ?? throw new InvalidOperationException("The trend record is not open.");
        var persian = new PersianCalendar(); bool fa = Loc.IsRtl;
        string MonthOf(DateOnly d) { var t = d.ToDateTime(TimeOnly.MinValue); return fa ? FormattableString.Invariant($"{persian.GetYear(t):0000}-{persian.GetMonth(t):00}") : d.ToString("yyyy-MM", CultureInfo.InvariantCulture); }
        var inventory = await _sp.GetRequiredService<InventoryCache>().GetAsync().ConfigureAwait(true);
        var (series, since, days) = await Task.Run(() => recorder.Read(MonthOf, inventory.Motherboard?.Product)).ConfigureAwait(true);
        return new
        {
            since, days,
            series = series.Select(s =>
            {
                int bar = s.Key.IndexOf('|'); string kind = s.Key[..bar]; var v = HealthTrend.Judge(kind, s.Value);
                return new { kind, part = s.Key[(bar + 1)..], state = v.State.ToString(), change = v.Change, from = v.From, to = v.To, months = s.Value.Select(m => new { key = m.Month, avg = Math.Round(m.Average, 1), n = m.Readings, days = m.Days }) };
            }),
        };
    });
}
