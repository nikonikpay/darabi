using System.Globalization;
namespace Mazesta.Diagnostics.Memory;

/// <summary>
/// Load, let go and start again: several cycles of <see cref="MemoryCycleWorker"/>, each in a process of its own, of changing sizes. It says
/// whether data compared wrong, and separately whether a worker process ended on its own. It does not test this program's own exit: that is
/// the exit observation's job (<see cref="ExitWatch"/>).
/// </summary>
public sealed class MemoryCycleExecutor(IMemoryProbe probe, IMemoryWorkerHost host) : ITestExecutor
{
    public static readonly TestDefinition Definition = new(new TestId("memory.cycle"), "Test_Memory_Cycle", 900,
        [new TestOption(MemoryPatternExecutor.SizeOption, "Test_Option_MemoryMb", TestOptionKind.Integer, "0"), MemoryPatternExecutor.TrimChoice]);
    TestDefinition ITestExecutor.Definition => Definition;

    /// <summary>Five-minute cycles, but at least three from a minute up, so both ways of letting go and every size come round.</summary>
    internal static int Cycles(int seconds) => seconds < 60 ? 1 : Math.Clamp(seconds / 300, 3, 24);
    private static readonly double[] Shares = [1.0, 0.6, 0.8];
    public const int MinCycleSeconds = 20;
    private const int Block = MemoryPatternExecutor.BlockBytes;

    public async Task<TestRunResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
    {
        var started = request.Clock.UtcNow; var options = request.Options ?? TestOptions.None(Definition);
        if (request.DurationSeconds <= 0) return TestRunResult.Unsupported(Definition.Id, started, "Duration must be positive.");
        var status = MemoryPatternExecutor.Status(probe, options); int asked = options.GetInt(MemoryPatternExecutor.SizeOption);
        long budget = MemoryPatternExecutor.Budget(status, asked, deep: true) / Block * Block;
        if (budget < Block) return TestRunResult.Unsupported(Definition.Id, started, "Not enough free RAM above the OS reserve for one 64 MiB block.");
        int cycles = Cycles(request.DurationSeconds), seconds = Math.Max(1, request.DurationSeconds / cycles);
        long errors = 0, checks = 0, largest = 0; int done = 0, blocks = 0, locked = 0; string fault = "", broke = ""; var exits = new List<string>();
        TestRunResult Result(TestOutcome outcome) => new(Definition.Id, outcome, started, request.Clock.UtcNow, errors, Evidence.SensorEvidence.Join(
            $"RAM load and let-go cycles; {done} of {cycles} cycles of {seconds} s ran to a normal exit of their own process; largest {largest >> 20} MiB; {checks} full checks; {errors} wrong word(s)"
            + (broke.Length > 0 ? $"; process failure (not a data error): {broke}" : "") + (fault.Length > 0 ? $"; {fault}" : "") + (exits.Count > 0 ? "; " + string.Join(", ", exits) : "")
            + "; this is the exit of the test's own worker process, not of this program",
            MemoryRules.Coverage(largest, status.TotalBytes, asked), blocks > 0 ? MemoryPatternExecutor.Locks(locked, blocks) : null, MemoryRules.TrimNote(options.Get(MemoryPatternExecutor.TrimOption) == "on"),
            Evidence.SensorEvidence.Read(request.Engine, Mazesta.Core.Hardware.HardwareKind.Memory, Mazesta.Core.Hardware.SensorRole.DimmTemp, started, request.Clock.UtcNow)?.Format("RAM temperature", "°C", includeMax: true)));

        for (int i = 0; i < cycles; i++)
        {
            if (ct.IsCancellationRequested) return Result(errors > 0 ? TestOutcome.Failed : TestOutcome.Cancelled);
            long bytes = i % Shares.Length == 0 ? budget : Math.Max(Block, (long)(budget * Shares[i % Shares.Length]) / Block * Block);
            string phase = "start", resultLine = ""; int cycle = i;
            request.Note("Log_MemCycle_Start", null, cycle + 1, cycles, bytes >> 20);
            int code = await host.RunAsync(seconds, bytes, cycle % 2 == 0, line =>
            {
                if (line.StartsWith("phase ", StringComparison.Ordinal))
                {
                    phase = line[6..];
                    request.Progress?.Invoke(new TestProgress(Math.Clamp((cycle + PhaseShare(phase)) / cycles, 0, 1), "Test_Status_Running"));
                    request.Note("Log_MemCycle_Phase", null, cycle + 1, phase);
                }
                else if (line.StartsWith("fault ", StringComparison.Ordinal)) { if (fault.Length == 0) fault = line[6..]; request.NoteError("Log_MemCycle_Fault", null, line[6..]); }
                else if (line.StartsWith("result ", StringComparison.Ordinal)) resultLine = line;
            }, ct).ConfigureAwait(false);
            var values = resultLine.Split(' ').Select(p => p.Split('=')).Where(p => p.Length == 2).ToDictionary(p => p[0], p => long.Parse(p[1], CultureInfo.InvariantCulture));
            errors += values.GetValueOrDefault("errors"); checks += values.GetValueOrDefault("checks");
            if (values.Count == 0 && fault.StartsWith("first wrong", StringComparison.Ordinal)) errors = Math.Max(errors, 1);   // the worker died after it found one
            exits.Add($"cycle {cycle + 1}: exit {code}");
            if (ct.IsCancellationRequested) return Result(errors > 0 ? TestOutcome.Failed : TestOutcome.Cancelled);
            if (code != 0 || values.Count == 0) { broke = $"cycle {cycle + 1} ended with exit code {code} (0x{code:X8}) in phase '{phase}'"; return Result(errors > 0 ? TestOutcome.Failed : TestOutcome.Error); }
            done++; largest = Math.Max(largest, values.GetValueOrDefault("blocks") * Block);
            // The worst cycle's lock is what the result says.
            int b = (int)values.GetValueOrDefault("blocks"), l = (int)values.GetValueOrDefault("locked");
            if (blocks == 0 || (double)l / Math.Max(1, b) < (double)locked / blocks) (blocks, locked) = (b, l);
        }
        request.Progress?.Invoke(new TestProgress(1, "Test_Status_Running"));
        bool complete = done == cycles && seconds >= MinCycleSeconds;
        long made = locked > 0 ? checks : 0;
        return Result(MemoryRules.Judge(errors, complete, largest, status.TotalBytes, asked, locked, blocks))
            with { Checks = made, TestedBytes = made > 0 ? largest : 0, Short = MemoryRules.Shortfall(made, complete, largest, status.TotalBytes, asked, locked, blocks) };
    }

    private static double PhaseShare(string phase) => phase switch
    {
        "load" => 0.05, "witness kept, the rest freed" or "all freed" => 0.45, "taken again beside the witness" or "taken again" => 0.52,
        "load after letting go" => 0.55, "idle before the end" => 0.86, "final check" => 0.94, "free" => 0.97, "exit" => 1, _ => 0,
    };
}
