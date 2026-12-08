namespace Mazesta.Core.Rgb;

/// <summary>Reads the detailed (trace) log the lights' server writes while it searches for devices: one "X is enabled" line before each device search, "X detection end" after most of them.</summary>
public static class RgbScanLog
{
    private const string Tag = "[DetectionManager] ", Starts = " is enabled";

    /// <summary>The search that was still running when the log ends, or null. A search that wrote its end, or that a new section or the end of the whole scan came after, is not it:
    /// some searches (USB, serial) write no end line, so "has no end line" alone would blame an innocent one.</summary>
    public static string? Culprit(IEnumerable<string> lines)
    {
        string? running = null;
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd(); int at = line.IndexOf(Tag, StringComparison.Ordinal);
            if (at >= 0 && line.EndsWith(Starts, StringComparison.Ordinal)) running = line[(at + Tag.Length)..^Starts.Length];
            else if (running is not null && ((at >= 0 && line[(at + Tag.Length)..] == running + " detection end") || (line.Contains("]|", StringComparison.Ordinal) && IsSection(line)))) running = null;
        }
        return running;
    }

    /// <summary>Whether the search for devices has finished.</summary>
    public static bool Completed(IEnumerable<string> lines) => lines.Any(l => l.Contains("Detection completed", StringComparison.Ordinal));

    /// <summary>The server's first line saying it could not open the sensor driver (its memory-bus lights are then missing, and it carries on), or null. A bus module
    /// that merely does not fit this board says "module initialization aborted" and is not that.</summary>
    public static string? DriverRefused(IEnumerable<string> lines) => lines.FirstOrDefault(l => l.Contains(", PawnIO initialization aborted", StringComparison.Ordinal))?.Trim();

    private static bool IsSection(string line) => line.Contains("Detecting ", StringComparison.Ordinal) || line.Contains("Detection completed", StringComparison.Ordinal);
}
