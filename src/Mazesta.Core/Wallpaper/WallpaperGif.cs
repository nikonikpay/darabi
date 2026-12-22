namespace Mazesta.Core.Wallpaper;

/// <summary>Which of a GIF's frames are drawn, and for how long. A whole screen is painted by the processor at most 20 times a second; a faster GIF
/// leaves frames out instead of running slower than it should.</summary>
public static class WallpaperGif
{
    public const int Shortest = 50;

    /// <param name="hundredths">Each frame's delay in 1/100 s; 0 and 1 mean "not said", which every browser plays as 10.</param>
    public static (int Frame, int Milliseconds)[] Schedule(IReadOnlyList<int> hundredths, int speedPercent)
    {
        var shown = new List<(int Frame, int Milliseconds)>(); int from = 0; double due = 0;
        for (int i = 0; i < hundredths.Count; i++)
        {
            due += (hundredths[i] <= 1 ? 10 : hundredths[i]) * 1000.0 / speedPercent;
            if (due < Shortest && (i < hundredths.Count - 1 || shown.Count == 0)) continue;
            int ms = Math.Max(1, (int)due); shown.Add((from, ms)); due -= ms; from = i + 1;
        }
        return [.. shown];
    }
}
