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

    private static bool IsSection(string line) => line.Contains("Detecting ", StringComparison.Ordinal) || line.Contains("Detection completed", StringComparison.Ordinal);
}
