using Mazesta.Core.Hardware;
namespace Mazesta.Monitoring;
public static class StaleDetector
{
    public const int StaleMultiplier = 3;
    public static readonly TimeSpan MinimumLimit = TimeSpan.FromSeconds(5);
    public static DataQuality Apply(SensorReading r, NodeStatus? status, TimeSpan cadence, DateTimeOffset now)
    {
        if (r.Quality != DataQuality.Ok) return r.Quality;
        if (status is null || !status.IsOk || status.LastSuccessfulUpdate is null) return DataQuality.Stale;
        // Never under a few seconds: a poll takes about half a second by itself, and one hiccup under full load (a drive or the driver
        // answering late) turned every number of the overlay into a dash for the moment it lasted.
        var limit = cadence * StaleMultiplier; if (limit < MinimumLimit) limit = MinimumLimit;
        return now - status.LastSuccessfulUpdate.Value > limit ? DataQuality.Stale : DataQuality.Ok;
    }
}
