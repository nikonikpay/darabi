using System.IO; using System.Security.Cryptography; using System.Text; using System.Text.Json; using Mazesta.Core.Health; using Mazesta.Core.Hardware; using Mazesta.Monitoring; using Mazesta.Persistence; using Mazesta.Reporting; using Microsoft.Extensions.Logging; using Microsoft.Win32;
namespace Mazesta.App;

/// <summary>
/// Keeps the months-long record behind the trend page (<see cref="HealthTrend"/>) in <c>Data/history/health-trend-*.json</c>, one file per computer: the portable copy visits many.
/// It only listens to the polls the app makes anyway (the resting copy's hourly ones for the tray too), takes one reading a minute and writes at most every ten, so it costs nothing of its own.
/// On its first day it also reads the saved reports, so the chart does not start empty where the app has been used for months.
/// </summary>
public sealed class TrendRecorder : IDisposable
{
    private readonly PollingEngine _engine; private readonly AppPaths _paths; private readonly ILogger _log; private readonly string _file;
    private readonly Lock _gate = new(); private readonly TrendSampler _sampler = new(); private HealthTrend _trend = new(); private bool _dirty; private DateTimeOffset _saved = DateTimeOffset.UtcNow;

    public TrendRecorder(PollingEngine engine, AppPaths paths, ILogger log)
    {
        _engine = engine; _paths = paths; _log = log; _file = Path.Combine(paths.HistoryDir, $"health-trend-{MachineKey(paths.Flash)}.json");
        try { if (File.Exists(_file)) _trend = JsonSerializer.Deserialize<HealthTrend>(File.ReadAllText(_file)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            log.LogWarning(e, "The trend record is unreadable; set aside and started again");
            try { File.Move(_file, _file + ".corrupt", overwrite: true); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        }
        engine.SnapshotPublished += OnSnapshot;
    }

    /// <summary>The board and the processor: the record outlives a new Windows. A copy on a flash drive adds the Windows install, since a shop meets the same board many times.</summary>
    private static string MachineKey(bool flash)
    {
        const string bios = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS";
        string id = $"{Registry.GetValue(bios, "BaseBoardManufacturer", null)}|{Registry.GetValue(bios, "BaseBoardProduct", null)}|{Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null)}"
            + (flash ? "|" + Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null) : "");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();
    }

    private void OnSnapshot(SensorSnapshot s)
    {
        lock (_gate)
        {
            foreach (var (series, value) in _sampler.Take(s.Timestamp, _engine.Hardware, s.Readings)) { _trend.Add(DateOnly.FromDateTime(s.Timestamp.LocalDateTime), series, value); _dirty = true; }
            if (_dirty && s.Timestamp - _saved > TimeSpan.FromMinutes(10)) Save();
        }
    }

    /// <summary>The months of every series, after the saved reports of this computer have been read once.</summary>
    public (IReadOnlyDictionary<string, IReadOnlyList<TrendMonth>> Series, string? Since, int Days) Read(Func<DateOnly, string> monthOf, string? board)
    {
        bool read; lock (_gate) read = _trend.ReportsRead;
        // board is null while the inventory is still being read: asked again at the next look
        var old = read || board is null ? null : FromReports(board);
        lock (_gate)
        {
            if (old is not null && !_trend.ReportsRead) { foreach (var (day, series, value, n) in old) _trend.Add(day, series, value, n); _trend.ReportsRead = true; _dirty = true; Save(); }
            return (_trend.Months(monthOf), _trend.Days.Keys.Min(StringComparer.Ordinal), _trend.Days.Count);
        }
    }

    /// <summary>The runs of the saved reports that kept a part at full load on average, from before the record began. Idle temperatures are not taken from them: a chip beside a busy one is not at rest.</summary>
    private List<(DateOnly Day, string Series, double Value, int Readings)> FromReports(string board)
    {
        var store = new ReportStore(_paths.ReportsDir); var found = new List<(DateOnly, string, double, int)>();
        foreach (var stored in store.List())
        {
            SessionReport? r = null;
            try { r = store.Load(stored); } catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
            if (r is null || !string.Equals(r.Machine.Motherboard?.Product, board, StringComparison.OrdinalIgnoreCase)) continue;
            var day = DateOnly.FromDateTime(r.StartedAt.LocalDateTime); int minutes = Math.Clamp((int)(r.FinishedAt - r.StartedAt).TotalMinutes, 1, 600);
            foreach (var part in r.Sensors.GroupBy(s => s.Hardware))
            {
                double? Of(params string[] roles) => part.Where(s => roles.Contains(s.Role)).Select(s => (double?)s.Average).Max();
                if (Of(nameof(SensorRole.CpuTotalLoad)) >= HealthTrend.LoadFrom && Of(nameof(SensorRole.CpuPackageTemp), nameof(SensorRole.CpuTctlTdie)) is { } cpu) found.Add((day, "cpu-load|" + part.Key, cpu, minutes));
                if (Of(nameof(SensorRole.GpuLoad3D)) >= HealthTrend.LoadFrom && Of(nameof(SensorRole.GpuCoreTemp)) is { } gpu) found.Add((day, "gpu-load|" + part.Key, gpu, minutes));
            }
        }
        _log.LogInformation("Trend: {Count} full-load runs taken from the saved reports", found.Count);
        return found;
    }

    private void Save()
    {
        _saved = DateTimeOffset.UtcNow;
        try { Directory.CreateDirectory(_paths.HistoryDir); string tmp = _file + ".tmp"; File.WriteAllText(tmp, JsonSerializer.Serialize(_trend)); File.Move(tmp, _file, overwrite: true); _dirty = false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log.LogWarning(e, "The trend record was not saved"); }
    }

    public void Dispose() { _engine.SnapshotPublished -= OnSnapshot; lock (_gate) if (_dirty) Save(); }
}
