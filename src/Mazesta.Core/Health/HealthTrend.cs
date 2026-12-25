using Mazesta.Core.Hardware;
namespace Mazesta.Core.Health;

public enum TrendState { TooLittle, Steady, Better, Worse }

/// <summary>One month of one series: the average of its readings, and how many readings and days stand behind it.</summary>
public sealed record TrendMonth(string Month, double Average, int Readings, int Days);
/// <summary>The last month against the first one with enough readings; <see cref="Change"/> is null while there are not two such months.</summary>
public sealed record TrendVerdict(TrendState State, double? Change, string? From, string? To);

/// <summary>Sum and count of one series over one day.</summary>
public sealed class TrendDay { public double Sum { get; set; } public int N { get; set; } }

/// <summary>
/// The computer's readings over months, one small row a day. A temperature only says something next to another taken at the same load, so
/// the readings are kept apart as idle and full load (<see cref="IdleBelow"/>, <see cref="LoadFrom"/>), per part by its name: a new graphics card starts a
/// line of its own instead of looking like a change of the old one. A series is <c>kind|part</c>.
/// </summary>
public sealed class HealthTrend
{
    public const double IdleBelow = 20, LoadFrom = 70;
    /// <summary>Fewer readings (one a minute) than this in a month and it is shown but not judged.</summary>
    public const int EnoughReadings = 10;
    private const int KeepDays = 800;
    public Dictionary<string, Dictionary<string, TrendDay>> Days { get; set; } = [];
    /// <summary>The reports saved before the record began have been read into it.</summary>
    public bool ReportsRead { get; set; }

    public void Add(DateOnly day, string series, double value, int readings = 1)
    {
        if (!double.IsFinite(value) || readings <= 0) return;
        string key = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (!Days.TryGetValue(key, out var row))
        {
            Days[key] = row = [];
            string oldest = day.AddDays(-KeepDays).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            foreach (var old in Days.Keys.Where(k => string.CompareOrdinal(k, oldest) < 0).ToList()) Days.Remove(old);
        }
        if (!row.TryGetValue(series, out var d)) row[series] = d = new();
        d.Sum = Math.Round(d.Sum + value * readings, 2); d.N += readings;
    }

    /// <summary>Every series with its months in order; <paramref name="monthOf"/> names a day's month in the reader's calendar (it must sort as text).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<TrendMonth>> Months(Func<DateOnly, string> monthOf)
        => Days.SelectMany(d => d.Value.Select(s => (Month: monthOf(DateOnly.ParseExact(d.Key, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)), Series: s.Key, s.Value)))
            .Where(x => x.Value.N > 0).GroupBy(x => x.Series).ToDictionary(g => g.Key, g => (IReadOnlyList<TrendMonth>)[.. g.GroupBy(x => x.Month)
                .Select(m => new TrendMonth(m.Key, m.Sum(x => x.Value.Sum) / m.Sum(x => x.Value.N), m.Sum(x => x.Value.N), m.Count())).OrderBy(m => m.Month, StringComparer.Ordinal)]);

    /// <summary>What the months say. A temperature must move by 6 degrees (a warmer room alone makes 3 to 5), a fan by a fifth of its speed, a drive's life by 3 points.</summary>
    public static TrendVerdict Judge(string kind, IReadOnlyList<TrendMonth> months)
    {
        bool life = kind == "life", fan = kind.StartsWith("fan", StringComparison.Ordinal);
        var enough = months.Where(m => life || m.Readings >= EnoughReadings).TakeLast(12).ToList();
        if (enough.Count < 2) return new(TrendState.TooLittle, null, null, null);
        var (first, last) = (enough[0], enough[^1]); double change = last.Average - first.Average;
        double limit = life ? 3 : fan ? first.Average * 0.2 : 6;
        // a month too thin to start from still speaks against a change: when it was already at today's level, the first full month was the odd one
        if (Math.Abs(change) >= limit && months.TakeWhile(m => m != first).Any(m => Math.Abs(last.Average - m.Average) < limit)) return new(TrendState.TooLittle, null, null, null);
        // hotter is worse; a fan that turns slower at the same load and a drive with less life left are worse too
        var state = Math.Abs(change) < limit || limit <= 0 ? TrendState.Steady : (life || fan ? change < 0 : change > 0) ? TrendState.Worse : TrendState.Better;
        return new(state, change, first.Month, last.Month);
    }
}

/// <summary>Turns the monitor's polls into the trend's readings, at most one a minute. A full-load reading counts only when the part was already at full load a minute before
/// (the first seconds of a load are still cool), and an idle one only when it was not at load then (a chip fresh from a game is still hot).</summary>
public sealed class TrendSampler
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(1), Gap = TimeSpan.FromSeconds(150);
    private readonly Dictionary<HardwareId, (DateTimeOffset At, bool Load, bool Idle)> _last = [];
    private DateTimeOffset _at = DateTimeOffset.MinValue;

    public IReadOnlyList<(string Series, double Value)> Take(DateTimeOffset now, IReadOnlyList<HardwareNode> nodes, IReadOnlyList<SensorReading> readings)
    {
        if (now >= _at && now - _at < Every) return [];
        _at = now;
        var byId = readings.Where(r => r.Value is not null && r.Quality == DataQuality.Ok).ToDictionary(r => r.Id, r => r.Value!.Value);
        double? Max(HardwareNode n, params SensorRole[] roles) => n.Sensors.Where(s => roles.Contains(s.Role) && byId.ContainsKey(s.Id)).Select(s => (double?)byId[s.Id]).Max();
        var names = new Dictionary<string, int>(); var found = new List<(string, double)>();
        // two equal drives or cards: the second one is told apart by a number
        string Name(HardwareNode n) { int i = names[n.Name] = names.GetValueOrDefault(n.Name) + 1; return i == 1 ? n.Name : $"{n.Name} ({i})"; }
        void Put(string kind, string name, double? v) { if (v is { } x) found.Add(($"{kind}|{name}", x)); }
        string? State(HardwareNode n, double? load)
        {
            if (load is not { } l) return null;
            bool high = l >= HealthTrend.LoadFrom, low = l < HealthTrend.IdleBelow, had = _last.TryGetValue(n.Id, out var was) && now - was.At <= Gap;
            _last[n.Id] = (now, high, low);
            return high ? had && was.Load ? "load" : null : low && (!had || was.Idle) ? "idle" : null;
        }
        foreach (var n in nodes)
            switch (n.Kind)
            {
                case HardwareKind.Cpu when (Max(n, SensorRole.CpuPackageTemp, SensorRole.CpuTctlTdie) ?? Max(n, SensorRole.CpuCoreTemp)) is { } t:
                    string cpu = Name(n);
                    if (State(n, Max(n, SensorRole.CpuTotalLoad)) is { } c)
                    {
                        Put("cpu-" + c, cpu, t);
                        if (c == "load") Put("fan-cpu", cpu, nodes.SelectMany(x => x.Sensors).Where(s => s.Role == SensorRole.CpuFan && byId.GetValueOrDefault(s.Id) > 0).Select(s => (double?)byId[s.Id]).Max());
                    }
                    break;
                case HardwareKind.Gpu when !GpuKind.Integrated(n.Name, false) && Max(n, SensorRole.GpuCoreTemp) is { } t:
                    string gpu = Name(n);
                    if (State(n, Max(n, SensorRole.GpuLoad3D) ?? Max(n, SensorRole.GpuLoadD3D3D, SensorRole.GpuLoadCompute)) is { } g)
                    {
                        Put("gpu-" + g, gpu, t);
                        if (g == "load") Put("fan-gpu", gpu, Max(n, SensorRole.GpuFanRpm) is > 0 and var rpm ? rpm : null);
                    }
                    break;
                case HardwareKind.Storage:
                    string drive = Name(n);
                    Put("drive", drive, Max(n, SensorRole.StorageTemp)); Put("life", drive, Max(n, SensorRole.StorageRemainingLife) ?? 100 - Max(n, SensorRole.StorageWear));
                    break;
            }
        return found;
    }
}
