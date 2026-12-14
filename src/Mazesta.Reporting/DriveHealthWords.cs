namespace Mazesta.Reporting;

internal static class DriveHealthWords
{
    /// <summary>Windows' verdict made stricter by the life left, the same rule as the app's own pages (<see cref="Core.Health.DriveAttention"/>).</summary>
    public static string? Verdict(string? status, int? wearPercent) => Core.Health.DriveAttention.Verdict(status, wearPercent);
}
