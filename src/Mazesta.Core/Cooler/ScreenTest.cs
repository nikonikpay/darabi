namespace Mazesta.Core.Cooler;

/// <summary>A cooler's screen that can be told a setting and asked which way it is turned (null: it did not say).</summary>
public interface ICoolerScreen
{
    void Apply(ScreenSetting setting);
    int? ReadRotation();
}

/// <summary>One quarter turn asked for, and whether the cooler then reported it.</summary>
public sealed record RotationStep(int Rotation, bool Confirmed);

/// <summary>What the screen test did. <see cref="Restored"/>: the last setting, back to the rotation found at the start, was accepted. Brightness cannot be read back:
/// <see cref="BrightnessSent"/> says only that the cooler took the commands; whether the screen changed is for the person watching.</summary>
public sealed record ScreenTestResult(int? RotationBefore, IReadOnlyList<RotationStep> Rotations, bool BrightnessSent, bool Restored, string? Error);

/// <summary>The screen test: the picture is turned each quarter turn, each checked against the cooler's own report, then made bright and dim in turn for the eye,
/// and left turned as it was found. The brightness found cannot be read, so it ends at <see cref="RestingBrightness"/> (the maker's program, started again, puts its own).</summary>
public static class ScreenTest
{
    public const int RestingBrightness = 70;
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100), TurnShown = TimeSpan.FromSeconds(2), LightShown = TimeSpan.FromSeconds(2.5);
    private const int Polls = 10;

    /// <param name="step">Told what is about to be shown: ("turn", quarter turns) or ("light", percent).</param>
    public static async Task<ScreenTestResult> RunAsync(ICoolerScreen screen, Func<TimeSpan, CancellationToken, Task> wait, Action<string, int>? step, CancellationToken ct)
    {
        int? before = null; var turns = new List<RotationStep>(); bool light = false, restored = false, changed = false; string? error = null;
        try
        {
            before = screen.ReadRotation() ?? throw new InvalidOperationException("The cooler did not report which way its screen is turned.");
            // the rotation found comes last, so that every step is a change that can be seen and reported
            foreach (int turn in Enumerable.Range(1, 4).Select(i => (before.Value + i) % 4))
            {
                ct.ThrowIfCancellationRequested();
                step?.Invoke("turn", turn); changed = true;
                screen.Apply(new(false, turn, RestingBrightness));
                bool seen = false;
                for (int i = 0; i < Polls && !seen; i++) { await wait(Poll, ct); seen = screen.ReadRotation() == turn; }
                turns.Add(new(turn, seen));
                await wait(TurnShown, ct);
            }
            foreach (int percent in new[] { ScreenSetting.Brightest, ScreenSetting.Dimmest, ScreenSetting.Brightest, ScreenSetting.Dimmest })
            {
                step?.Invoke("light", percent);
                screen.Apply(new(false, before.Value, percent));
                await wait(LightShown, ct);
            }
            light = true;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException) { error = e.Message; }
        finally
        {
            // also after a cancel: the screen is never left dim or on its side
            if (changed)
                try { screen.Apply(new(false, before!.Value, RestingBrightness)); restored = true; }
                catch (Exception e) when (e is IOException or InvalidOperationException) { error ??= e.Message; }
        }
        return new(before, turns, light, restored || !changed, error);
    }
}
