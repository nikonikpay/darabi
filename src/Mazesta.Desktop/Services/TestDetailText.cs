using System.Text.RegularExpressions; using Mazesta.Desktop.Localization;
namespace Mazesta.Desktop.Services;

/// <summary>One line of a test's detail for the page: its text, and whether it is still the executor's own English (shown left to right).</summary>
public sealed record DetailLine(string Text, bool Latin);

/// <summary>
/// A test's detail, as its executor wrote it (one English line, parts joined by "; "), turned into separate lines in the user's language. Only
/// the parts whose form is known are worded again, with the same numbers; a part that is not recognised is kept exactly as written, on a line
/// of its own, so nothing is dropped and nothing is guessed. The report keeps the executor's original line.
/// </summary>
public static partial class TestDetailText
{
    private static readonly Dictionary<string, string> Labels = new(StringComparer.Ordinal)
    {
        ["GPU load"] = "Detail_L_GpuLoad", ["CPU load"] = "Detail_L_CpuLoad", ["GPU core"] = "Detail_L_GpuCore", ["GPU temperature"] = "Detail_L_GpuCore", ["GPU hot spot"] = "Detail_L_GpuHotSpot",
        ["GPU power"] = "Detail_L_GpuPower", ["GPU clock"] = "Detail_L_GpuClock", ["average effective clock"] = "Detail_L_CpuEffClock", ["CPU core clock"] = "Detail_L_CpuCoreClock", ["GPU memory clock"] = "Detail_L_GpuMemClock", ["CPU package power"] = "Detail_L_CpuPower", ["CPU temperature"] = "Detail_L_CpuTemp", ["VRAM in use"] = "Detail_L_VramUsed",
        ["VRAM temperature"] = "Detail_L_VramTemp", ["RAM temperature"] = "Detail_L_RamTemp", ["memory controller load"] = "Detail_L_MemCtrlLoad",
    };
    private static readonly Dictionary<string, string> Counts = new(StringComparer.Ordinal)
    {
        ["dispatches"] = "Detail_C_Dispatches", ["threads"] = "Detail_C_Threads", ["iterations"] = "Detail_C_Iterations", ["passes"] = "Detail_C_Passes", ["frames"] = "Detail_C_Frames",
        ["blocks"] = "Detail_C_Blocks", ["transforms"] = "Detail_C_Transforms", ["core visits"] = "Detail_C_CoreVisits", ["multiplies"] = "Detail_C_Multiplies", ["check frames"] = "Detail_C_CheckFrames",
        ["sent"] = "Detail_C_Sent", ["repeats compared"] = "Detail_C_Repeats", ["errors"] = "Detail_C_Errors",
    };

    /// <summary>A sentence whose form is known: its pattern (the whole part), and how it is said with the same numbers.</summary>
    /// <remarks><see cref="Tail"/> names a group that is somebody else's English (Windows' message, a driver's error): it follows on a line of
    /// its own, left to right, instead of sitting inside the worded sentence.</remarks>
    private sealed record Rule(Regex Pattern, Func<Match, string> Say, int Tail)
    {
        public IEnumerable<DetailLine> Lines(Match m) { yield return new(Say(m), false); if (Tail > 0 && m.Groups[Tail].Value is { Length: > 0 } tail) yield return new(tail, true); }
    }
    private static Rule R(string pattern, string key, Func<Match, object[]>? args = null, int tail = 0)
        => new(new Regex("^" + pattern + "$", RegexOptions.CultureInvariant), m => Loc.Format(key, args?.Invoke(m) ?? [.. m.Groups.Values.Skip(1).Select(g => (object)g.Value)]), tail);
    private static string G(Match m, int i) => m.Groups[i].Value;

    /// <summary>Details that are one sentence (often with a "; " of their own): why a test could not run, or that it broke.</summary>
    private static readonly Lazy<Rule[]> Whole = new(() =>
    [
        R(@"Duration must be positive\.", "Detail_W_Duration"),
        R(@"The test itself failed \((.+)\); nothing is known about the part from this run\.", "Detail_W_Error"),
        R(@"Only (\d+) MiB of free RAM is available above the OS reserve; at least (\d+) MiB is needed\.", "Detail_W_LittleRam"),
        R(@"Only (\d+) MiB of VRAM can safely be tested; at least (\d+) MiB is needed\.", "Detail_W_LittleVram"),
        R(@"A (\d+)x\d+ matrix needs (\d+) MiB; only (\d+) MiB of RAM is free\.", "Detail_W_LinpackRam"),
        R(@"Too little free RAM for even one FFT worker \((\d+) MiB each, above the reserve Windows needs\)\.", "Detail_W_FftRam"),
        R(@"Not enough free RAM above the OS reserve for one 64 MiB block\.", "Detail_W_NoBlock"),
        R(@"The sequence cannot be read: (.+)", "Detail_W_Sequence", _ => [], tail: 1),
        R(@"Windows did not give the (\d+) MiB a (\d+)x\d+ matrix needs\.", "Detail_W_LinpackNone"),
        R(@"No network adapter is connected\.", "Detail_W_NoAdapter"),
        R(@"Windows reported no processor cores\.", "Detail_W_NoCores"),
        R(@"No drive reported a SMART health status\.", "Detail_W_NoSmart"),
        R(@"Windows did not report drive health: (.+)", "Detail_W_SmartFailed", tail: 1),
        R(@"no internet connection", "Detail_W_NoInternet"),
        R(@"The driver refused to allocate any VRAM buffer\.", "Detail_W_NoVramBuffer"),
        R(@"No DirectX 12 hardware GPU is available\.", "Detail_W_NoGpu"),
        R(@"(\d+) MiB free; the test file \((\d+) MiB\) plus a 1 GiB margin does not fit\.", "Detail_W_StorageRoom"),
        R(@"No LAN partner was given: start the LAN partner on another computer and enter its address\.", "Detail_W_NoLanPartner"),
        R(@"The LAN test needs at least 3 seconds\.", "Detail_W_LanShort"),
        R(@"The CPU does not support '(.+)'\.", "Detail_W_CpuLacks"),
        R(@"'(.+)' is not an IP address and did not resolve\.", "Detail_W_NotAnAddress"),
        R(@"'(.+)' is not an IPv4 address \(optionally with :port\)\.", "Detail_W_NotIpv4"),
        R(@"The LAN partner at (\S+) did not answer \((\w+)\): is the partner switched on there, and does its firewall let port (\d+) in\?", "Detail_W_LanSilent"),
        R(@"The connection to (\S+) was lost during the test \((.+)\); nothing is concluded about the network from a run that did not finish\.", "Detail_W_LanLost"),
        R(@"Pulse and gap lengths must be positive\.", "Detail_W_Pulse"),
        R(@"The first rendered frame is not a valid image \(non-finite values or no contrast\)\.", "Detail_W_BadFrame"),
    ]);

    private static readonly Lazy<Rule[]> Parts = new(() =>
    [
        R(@"stopped by the temperature guard: (\w+) reached (\d+) °C \((ceiling|limit) (\d+) °C(?: held)?\)", "Detail_Heat", m => [Loc.Get("Thermal_" + G(m, 1)), G(m, 2), G(m, 4), Loc.Get("Detail_Heat_" + G(m, 3))]),
        R(@"no temperature was read from the card", "Detail_Gpu_NoTemp"),
        // ——— processor ———
        R(@"matrix load (\d+)x\d+, (\d+) fixed input sets, every product checked in full against a precomputed checksum", "Detail_Cpu_Matrix"),
        R(@"full load in (\d+) stages of (\d+) s on (\d+) threads, every block checked against a value worked out in advance", "Detail_Cpu_Stress"),
        R(@"(matrix|integer|hash): (\d+) blocks in (\d+) s, (\d+) wrong", "Detail_Cpu_StressStage", m => [Loc.Get("Test_Cpu_Stage_" + char.ToUpperInvariant(G(m, 1)[0]) + G(m, 1)[1..]), G(m, 2), G(m, 3), G(m, 4)]),
        R(@"part load: (\d+)% for (\d+) s, then (\d+)% for (\d+) s, in turn", "Detail_Cpu_StressSwing"),
        R(@"part load: held at (\d+)%", "Detail_Cpu_StressHeld"),
        R(@"memory filled: (\d+) systems, (\d+) MiB \((.+)\)", "Detail_Cpu_LinpackFilled"),
        R(@"single-core cycling over (\d+) physical cores, ([\d.]+) s each, (variable|steady) load, matrix (\d+)x\d+", "Detail_Cpu_Cycle", m => [G(m, 1), G(m, 2), Loc.Get("Detail_Load_" + G(m, 3)), G(m, 4)]),
        R(@"radix-2 complex FFT, N=(\d+) and N=(\d+), (\d+) threads", "Detail_Cpu_Fft"),
        R(@"radix-2 complex FFT, N=(\d+) and N=(\d+), (\d+) threads of (\d+) \(free RAM held \d+ workers of (\d+) MiB\)", "Detail_Cpu_FftFewer"),
        R(@"checked against a direct DFT \(relative error ([^)]+)\), an inverse round trip and Parseval, then bit for bit", "Detail_Cpu_FftChecks"),
        R(@"SHA-256 and Deflate round trip on (\d+) threads \(SHA extensions: (yes|no)\), every block checked against a precomputed hash", "Detail_Cpu_Hash", m => [G(m, 1), Loc.Get("Detail_" + G(m, 2))]),
        R(@"integer load \(multiply, 64-bit divide, shift, rotate, xor, branch\) on (\d+) threads, every block checked against a precomputed checksum", "Detail_Cpu_Integer"),
        R(@"vector FMA stress, (AVX-512|AVX2 \+ FMA|SSE2), (\d+) threads, every lane checked against a scalar reference", "Detail_Cpu_Vector"),
        R(@"Linpack \(LU with partial pivoting\), n=(\d+) \((\d+) MiB\), (\d+) threads", "Detail_Cpu_Linpack"),
        R(@"worst scaled residual (\S+) \(bound 16\)", "Detail_Cpu_Residual"),
        R(@"ran on (\d+) of (\d+) logical processors", "Detail_Cpu_Coverage"),
        R(@"ran on (\d+) of (\d+) logical processors \((.+)\)", "Detail_Cpu_CoverageSplit", m => [G(m, 1), G(m, 2), Coverage(G(m, 3))]),
        R(@"every core tested", "Detail_Cpu_EveryCore"),
        R(@"work per visit: matrix, (.+), integer", "Detail_Cpu_CycleWork"),
        R(@"wrong results by work: matrix (\d+), vector (\d+), integer (\d+)", "Detail_Cpu_WrongByWork"),
        R(@"not tested: core\(s\) (.+) - the result covers only the others", "Detail_Cpu_NotTested"),
        R(@"wrong results on (.+)", "Detail_Cpu_WrongOn", m => [G(m, 1).Replace("core ", Loc.Get("Detail_Word_Core") + " ", StringComparison.Ordinal)]),
        R(@"Windows refused pinning to core\(s\) (.+)", "Detail_Cpu_Unpinned"),
        R(@"compressed to ([\d.]+)%", "Detail_Cpu_Compressed"),
        R(@"([\d,.]+) GFLOPS( \(.+\))?", "Detail_Rate_Gflops"),
        R(@"([\d,.]+) Gop/s \(?integer\)?", "Detail_Gops"),
        R(@"([\d,.]+) MB/s of input", "Detail_Rate_Input"),
        R(@"single-core cycling over (\d+) physical cores, ([\d.]+) s each, (variable|steady) load, matrix (\d+)x\d+, (\d+) at a time", "Detail_Cpu_CycleGroup", m => [G(m, 1), G(m, 2), Loc.Get("Detail_Load_" + G(m, 3)), G(m, 4), G(m, 5)]),
        R(@"(\d+) block\(s\) computed a wrong result", "Detail_Cpu_WrongBlocks"),
        R(@"errors per lane (.+)", "Detail_Cpu_WrongLanes"),
        R(@"first wrong block on thread (\d+)", "Detail_Cpu_FirstBlock"),
        R(@"first wrong block on thread (\d+), lanes (.+)", "Detail_Cpu_FirstLanes"),
        R(@"first wrong block on thread (\d+): (.+)", "Detail_Cpu_FirstBlockWhat", m => [G(m, 1)], tail: 2),
        R(@"first wrong block in the (matrix|integer|hash) stage, thread (\d+): (.+)", "Detail_Cpu_FirstStage", m => [Loc.Get("Test_Cpu_Stage_" + char.ToUpperInvariant(G(m, 1)[0]) + G(m, 1)[1..]), G(m, 2)], tail: 3),
        R(@"first wrong transform: thread (\d+), N=(\d+)", "Detail_Cpu_FirstFft"),
        R(@"first wrong product: thread (\d+), input set (\d+), (\d+) cell\(s\) differ from a recomputation", "Detail_Cpu_FirstProduct"),
        R(@"the FFT disagrees with a direct DFT by (\S+) \(relative\) before the load started", "Detail_Cpu_FftWrong"),
        R(@"the reference transform failed its own check: (.+)", "Detail_Cpu_FftReference", _ => [], tail: 1),
        R(@"incomplete: (\d+) of the (\d+) systems were solved and verified", "Detail_Cpu_LinpackShort"),
        R(@"iteration (\d+): (\d+) value\(s\) of a matrix held in RAM changed while it waited its turn", "Detail_Cpu_LinpackHeld"),
        R(@"iteration (\d+): a zero pivot - the factorisation broke down", "Detail_Cpu_LinpackPivot"),
        R(@"iteration (\d+): residual (\S+) is above HPL's bound of 16", "Detail_Cpu_LinpackResidual"),
        R(@"iteration (\d+): the solution differs from iteration 1 \(same system, same operations\)", "Detail_Cpu_LinpackDiffers"),
        R(@"Everyday-use test", "Detail_Daily_Test"),
        R(@"cycle ([\d.]+) min, (\d+) whole cycle\(s\) in ([\d.]+) min", "Detail_Daily_Cycle"),
        R(@"((?:Bursts|Idle|Light|Spikes|Everyday) \d+ unit\(s\), \d+ wrong(?:, |$))+", "Detail_Daily_Units", m => [string.Join(Loc.Get("Detail_ListComma"), DailyPhase().Matches(m.Value).Select(p => Loc.Format("Detail_Daily_Phase", Loc.Get("Test_Daily_Phase_" + p.Groups[1].Value), p.Groups[2].Value, p.Groups[3].Value)))]),
        R(@"bursts reached (\d+) of (\d+) cores", "Detail_Daily_Bursts"),
        R(@"(\d+) wake\(s\) from idle", "Detail_Daily_Wakes"),
        R(@"Windows would not pin bursts to core\(s\) (.+)", "Detail_Daily_Unpinned"),
        R(@"wrong results on core\(s\) (.+)", "Detail_Daily_WrongOn"),
        R(@"first wrong result in phase (Bursts|Idle|Light|Spikes|Everyday): (.+)", "Detail_Daily_First", m => [Loc.Get("Test_Daily_Phase_" + G(m, 1))], tail: 2),
        R(@"(\S+) stage cycle, preset '(.+)', ([\d.]+) s per stage", "Detail_Cycle_Test"),
        R(@"(\S+): (Passed|Failed|Inconclusive|Error|Unsupported|Cancelled), (\d+) error\(s\), (\d+) run\(s\) of ≤([\d.]+) s(?: \((.+)\))?", "Detail_Cycle_Stage", m => [G(m, 1), Loc.Get("Test_Outcome_" + G(m, 2)), G(m, 3), G(m, 4), G(m, 5)], tail: 6),
        R(@"(\S+): skipped \(not supported here\)", "Detail_Cycle_Skipped"),
        R(@"(\S+): not reached", "Detail_Cycle_NotReached"),
        R(@"path tracing, (\d+)x(\d+) progressive, on (\d+) thread\(s\), (\d+) s per renderer", "Detail_Render_Method"),
        R(@"(own|embree|own-off): ([\d.]+) Mrays/s, tiles compared=(\d+), differing=(\d+)( \(too short for one tile to be drawn twice\))?", "Detail_Render_Engine", m => [Loc.Get("Detail_Render_" + G(m, 1).Replace('-', '_')), G(m, 2), G(m, 3), G(m, 4), G(m, 5).Length > 0 ? Loc.Get("Detail_Render_TooShort") : ""]),
        R(@"(own|embree|own-off): AVX-512 off in a process of its own, check picture [0-9A-F]+ equal before and after, ([\d.]+) Mrays/s", "Detail_Render_Off", m => [Loc.Get("Detail_Render_" + G(m, 1).Replace('-', '_')), G(m, 2)]),
        R(@"(own|embree|own-off): (.+)", "Detail_Render_Other", m => [Loc.Get("Detail_Render_" + G(m, 1).Replace('-', '_'))], tail: 2),
        R(@"(weakly compressible SPH water .+)", "Detail_Cfd_Water", _ => [], tail: 1),
        R(@"(explosion as combustion .+)", "Detail_Cfd_Blast", _ => [], tail: 1),
        R(@"(lattice Boltzmann .+)", "Detail_Cfd_Air", _ => [], tail: 1),
        R(@"no blast wave|the blast wave itself is not solved \(.+\)", "Detail_Cfd_NoWave", _ => []),
        R(@"(single precision, \d+-bit vectors .+)", "Detail_Cfd_Setup", _ => [], tail: 1),
        R(@"time solving: advection (\d+) %, pressure (\d+) %, forces, burning and the rest (\d+) %", "Detail_Cfd_TimeBlast"),
        R(@"time solving: sorting particles (\d+) %, density and forces (\d+) %, moving and the rest (\d+) %", "Detail_Cfd_TimeWater"),
        R(@"solved repeatedly from the same start and compared bit for bit after (\d+) steps", "Detail_Cfd_Repeats"),
        R(@"the run was too short to solve it twice", "Detail_Cfd_Short"),
        // ——— video ———
        R(@"Media Foundation hardware video \(DXVA, Direct3D 11\)", "Detail_Vid_Path"),
        R(@"(.+) decode: ([\d.]+) fps, every pass all (\d+) frames", "Detail_Vid_Decoded"),
        R(@"(.+) decode: decoded by the processor, not the card \(the card has no decoder for it\)", "Detail_Vid_Software"),
        R(@"(.+) decode: not supported here \((.+)\)", "Detail_Vid_NoDecoder", m => [G(m, 1)], tail: 2),
        R(@"(.+) decode: (\d+) pass\(es\) gave fewer than (\d+) frames", "Detail_Vid_DecodeShort"),
        R(@"(.+) encode: ([\d.]+) fps, (\d+) frames verified by playing them back \((.+)\)", "Detail_Vid_Encoded"),
        R(@"(.+) encode: no hardware encoder", "Detail_Vid_NoEncoder"),
        R(@"(.+) encode: not measured \((.+)\)", "Detail_Vid_EncodeFailed", m => [G(m, 1)], tail: 2),
        R(@"(.+) encode: (\d+) frames encoded but (\d+) came back", "Detail_Vid_EncodeShort"),
        // ——— memory ———
        R(@"RAM pattern test", "Detail_Mem_Pattern"),
        R(@"tested=(\d+) MiB", "Detail_Mem_Tested"),
        R(@"held=(\d+) MiB", "Detail_Mem_HeldSize"),
        R(@"passes=(\d+) of (\d+) patterns", "Detail_Mem_Passes"),
        R(@"passes=(\d+) of (\d+) patterns \(incomplete: not every pattern and algorithm ran; a longer run covers them all\)", "Detail_Mem_PassesShort"),
        R(@"moving inversions ×(\d+), block move ×(\d+), stride ×(\d+)", "Detail_Mem_Algorithms"),
        R(@"([\d,.]+) GB/s", "Detail_Rate_GbS"),
        R(@"covers only the RAM Windows let the test have, addressed by buffer offset, not physical address or slot", "Detail_Mem_Covers"),
        R(@"addressed by buffer offset, not physical address or slot", "Detail_Mem_Offsets"),
        R(@"Bit fade", "Detail_Mem_BitFade"),
        R(@"held (\d+) MiB as all ones, then all zeros, untouched for (.+?) - shorter than the (\d+) s a leaking cell needs to show", "Detail_Mem_HeldShort", m => [G(m, 1), Seconds(G(m, 2)), G(m, 3)]),
        R(@"held (\d+) MiB as all ones, then all zeros, untouched for (.+?)", "Detail_Mem_Held", m => [G(m, 1), Seconds(G(m, 2))]),
        R(@"run it longer for a result", "Detail_Mem_RunLonger"),
        R(@"held (\d+) MiB as all ones, then all zeros, each untouched for half the run", "Detail_Mem_HeldHalf"),
        R(@"(\d+) of (\d+) blocks locked in RAM", "Detail_Mem_Locked"),
        R(@"(\d+) of (\d+) blocks locked in RAM - Windows would not lock the rest, so they may have been paged out while waiting and their result says nothing about the RAM", "Detail_Mem_LockedSome"),
        R(@"(\d+)% of the (\d+) MiB installed RAM tested", "Detail_Mem_Share"),
        R(@"(\d+)% of the (\d+) MiB installed RAM tested - under the half a (?:full )?result needs: close other programs and run it again, or test the whole RAM from boot", "Detail_Mem_ShareLow"),
        R(@"(\d+)% of the (\d+) MiB installed RAM tested \(the asked (\d+) MiB were held\)", "Detail_Mem_ShareAsked"),
        R(@"(\d+)% of the (\d+) MiB installed RAM tested - (\d+) MiB were asked for and only (\d+) MiB could be held, so the asked coverage was not reached", "Detail_Mem_ShareShort"),
        R(@"other programs' memory was left alone", "Detail_Mem_LeftAlone"),
        R(@"other programs' working sets were trimmed before the test \(chosen\)", "Detail_Mem_Trimmed"),
        R(@"read again, the same block was right: a fault in reading or on the way, not a cell that holds a wrong value", "Detail_Mem_ReadAgainRight"),
        R(@"read again, the word at \+0x([0-9A-F]+) is still wrong: expected 0x([0-9A-F]+), read 0x([0-9A-F]+), (\d+) bit\(s\) differ \((.+)\)", "Detail_Mem_ReadAgainWrong"),
        R(@"first mismatch in buffer block (\d+) \(offset (\d+) MiB\) (?:during|while verifying) '(.+)'", "Detail_Mem_Mismatch"),
        R(@"first faded bytes in buffer block (\d+) \(offset (\d+) MiB\) after holding '(.+)'", "Detail_Mem_Faded"),
        R(@"first wrong word at (\S+) during '(.+)': buffer block (\d+) \+0x([0-9A-F]+) \(offset (\d+) MiB, not a physical address\), expected 0x([0-9A-F]+), read 0x([0-9A-F]+), xor 0x([0-9A-F]+), (\d+) bit\(s\) \((.+)\)", "Detail_Mem_WrongWord"),
        R(@"RAM sequence test, preset '(.+)'", "Detail_Mem_Sequence"),
        R(@"rounds=(\d+) \(first whole round done at (\d+) s\)", "Detail_Mem_Rounds"),
        R(@"rounds=(\d+) \(no whole round as written\)", "Detail_Mem_NoRound", _ => []),
        R(@"incomplete: (\d+) of (\d+) steps ran to their end(, nothing was checked)?", "Detail_Mem_Steps", m => [G(m, 1), G(m, 2), G(m, 3).Length > 0 ? Loc.Get("Detail_Mem_StepsUnchecked") : ""]),
        R(@"groups: (.+?)(?: \(too little time for the whole RAM in every chain: each took (\d+) MiB in turn\))?", "Detail_Mem_Groups", m => [SequenceGroup().Replace(G(m, 1), g => Loc.Format("Detail_Mem_Group", g.Groups[1].Value, g.Groups[2].Value, g.Groups[3].Value, g.Groups[4].Value, g.Groups[5].Value)).Replace(", ", Loc.Get("Detail_ListComma"), StringComparison.Ordinal), G(m, 2).Length > 0 ? Loc.Format("Detail_Mem_GroupsWindow", G(m, 2)) : ""]),
        R(@"short check only: no error seen in the chosen time, the main profile was not completed", "Detail_Mem_ShortCheck"),
        R(@"60 to 120 minutes are recommended for a deeper check", "Detail_Mem_Longer"),
        R(@"(\d+) sweeps, (\d+) checks, ~([\d.]+) GB/s of sweeps", "Detail_Mem_Sweeps"),
        R(@"(\d+) wrong word\(s\), (\d+) wrong bit\(s\)", "Detail_Mem_Wrong"),
        R(@"RAM load and let-go cycles", "Detail_Mem_CycleTest"),
        R(@"(\d+) of (\d+) cycles of (\d+) s ran to a normal exit of their own process", "Detail_Mem_Cycles"),
        R(@"largest (\d+) MiB", "Detail_Mem_CycleLargest"),
        R(@"(\d+) full checks", "Detail_Mem_CycleChecks"),
        R(@"(\d+) wrong word\(s\)", "Detail_Mem_CycleWrong"),
        R(@"process failure \(not a data error\): cycle (\d+) ended with exit code (-?\d+) \((0x[0-9A-F]+)\) in phase '(.+)'", "Detail_Mem_CycleBroke"),
        R(@"(cycle \d+: exit -?\d+(?:, cycle \d+: exit -?\d+)*)", "Detail_Mem_CycleExits", m => [G(m, 1).Replace("cycle ", "", StringComparison.Ordinal).Replace("exit ", "", StringComparison.Ordinal)]),
        R(@"this is the exit of the test's own worker process, not of this program", "Detail_Mem_CycleExitNote"),
        R(@"a processor calculation gave another result for the same input during '(.+)'", "Detail_Mem_CycleCpu"),
        R(@"the worker could not go on: (.+)", "Detail_Mem_CycleStuck", _ => [], tail: 1),
        // ——— storage ———
        R(@"drive (\S+)", "Detail_Sto_DriveAt"),
        R(@"needs attention: (.+)", "Detail_Sto_DriveBad"),
        R(@"health declining: (.+)", "Detail_Sto_Declining"),
        R(@"sequential unbuffered write-through I/O", "Detail_Sto_Sequential"),
        R(@"random 4K QD1 unbuffered write-through", "Detail_Sto_Random"),
        R(@"write ([\d.]+) MB/s", "Detail_Sto_Write"),
        R(@"read ([\d.]+) MB/s", "Detail_Sto_Read"),
        R(@"verified (\d+) MiB in (\d+) pass\(es\)", "Detail_Sto_Verified"),
        R(@"(\d+) verified blocks", "Detail_Sto_Blocks"),
        R(@"write ([\d.]+) IOPS, latency (.+)", "Detail_Sto_WriteIops", m => [G(m, 1), Latency(G(m, 2))]),
        R(@"read ([\d.]+) IOPS, latency (.+)", "Detail_Sto_ReadIops", m => [G(m, 1), Latency(G(m, 2))]),
        R(@"(\d+) short read\(s\)", "Detail_Sto_ShortReads"),
        R(@"(\d+) byte\(s\) read back wrong", "Detail_Sto_WrongBytes"),
        R(@"I/O error while exercising the drive: (.+)", "Detail_Sto_IoError", tail: 1),
        R(@"(.+) NVMe log: critical warning (.+), media errors (\d+), spare (\d+)% \(threshold (\d+)%\), used (\d+)%, unsafe shutdowns (\d+), error-log entries (\d+)", "Detail_Sto_NvmeLog",
            m => [G(m, 1), G(m, 2) == "none" ? Loc.Get("Detail_None") : G(m, 2), G(m, 3), G(m, 4), G(m, 5), G(m, 6), G(m, 7), G(m, 8)]),
        R(@"(.+): (Healthy|Warning|Unhealthy|Unknown)((?:, .+)?)", "Detail_Sto_Drive", m => [G(m, 1), Loc.Get("Detail_Drive_" + G(m, 2)), DriveFacts(G(m, 3))]),
        R(@"NVMe health log could not be read after the test \((\w+)\)", "Detail_Log_NvmeUnread"),
        R(@"WHEA log could not be read \((\w+)\)", "Detail_Log_WheaUnread"),
        R(@"storage event log could not be read \((\w+)\)", "Detail_Log_StorageUnread"),
        R(@"WHEA logged (\d+) hardware error record\(s\) during this test \(event ids ([\d, ]+)\): (.+)", "Detail_Log_Whea", tail: 3),
        R(@"Windows logged (\d+) storage event\(s\) during this test: (.+)", "Detail_Log_Storage", tail: 2),
        R(@"not proof of a failing drive on its own - check the cable, controller, driver and power too", "Detail_Log_StorageNote"),
        R(@"everyday drive use", "Detail_Sto_Daily"),
        R(@"(\d+) round\(s\)", "Detail_Sto_Rounds"),
        R(@"(\d+) verified mixed request\(s\) 4 KiB-1 MiB, 70/30 read/write, latency (.+)", "Detail_Sto_Mixed", m => [G(m, 1), Latency(G(m, 2))]),
        R(@"(\d+) MiB copied through the file system and read back uncached", "Detail_Sto_Copied"),
        R(@"(\d+) small files written, read and deleted", "Detail_Sto_Small"),
        R(@"slowest wake from idle ([\d.]+) ms", "Detail_Sto_Wake"),
        R(@"(\d+) request\(s\) over (\d+) ms", "Detail_Sto_Stalls"),
        R(@"(?:(\S+) )?read ([\d.]+) of ([\d.]+) GiB \(([\d.]+) %\) straight from the device, (\d+) MB/s", "Detail_Sto_Scan", m => [G(m, 1).Length > 0 ? G(m, 1) : Loc.Get("Detail_Sto_ScanDrive"), G(m, 2), G(m, 3), G(m, 4), G(m, 5)]),
        R(@"(\d+) bad sector\(s\)(?: at (.+))?", "Detail_Sto_Bad", m => [G(m, 1), G(m, 2).Length > 0 ? " (" + G(m, 2) + ")" : ""]),
        R(@"(\d+) read\(s\) over (\d+) ms \(slowest (\d+) ms\)", "Detail_Sto_Slow"),
        R(@"stopped after (\d+) bad sectors", "Detail_Sto_ScanBadStop"),
        R(@"stopped before the end of the drive", "Detail_Sto_ScanTime"),
        R(@"(\S+) not tested: (.+)", "Detail_Sto_ScanSkipped", m => [G(m, 1)], tail: 2),
        R(@"sustained sequential write of (\d+) MiB in 256 MiB slices, unbuffered write-through: first (\d+) MB/s, fell after ([\d.]+) GiB \(write cache\) to (\d+) MB/s, slowest slice (\d+) MB/s, overall (\d+) MB/s", "Detail_Sto_SustainedFell"),
        R(@"sustained sequential write of (\d+) MiB in 256 MiB slices, unbuffered write-through: first (\d+) MB/s, no lasting drop \(the cache, if any, is larger than this write\), slowest slice (\d+) MB/s, overall (\d+) MB/s", "Detail_Sto_SustainedKept"),
        R(@"sustained sequential write of (\d+) MiB in 256 MiB slices, unbuffered write-through: too short for the speed of one slice, overall (\d+) MB/s", "Detail_Sto_SustainedShort"),
        R(@"read back (\d+) MB/s, every byte checked", "Detail_Sto_ReadBack"),
        // ——— network ———
        R(@"ICMP to (\S+)", "Detail_Net_Icmp"),
        R(@"lost=([\d.]+)%", "Detail_Net_Lost"),
        R(@"latency min/avg/max ([\d.]+)/([\d.]+)/([\d.]+) ms", "Detail_Net_Latency"),
        R(@"jitter ([\d.]+) ms", "Detail_Net_Jitter"),
        R(@"jitter not measured \(fewer than 2 replies\)", "Detail_Net_NoJitter"),
        R(@"no reply at all - the target or a firewall may drop ICMP, or there is no route", "Detail_Net_NoReply"),
        R(@"try another target before blaming the network card", "Detail_Net_TryAnother"),
        R(@"links: (.+)", "Detail_Net_Links"),
        R(@"data moved one way only", "Detail_Net_OneWay"),
        R(@"LAN test with (\S+): upload (\d+) Mbit/s \((\d+) MB sent, (\d+) MB received by the partner, (\d+) wrong\), download (\d+) Mbit/s \((\d+) MB, (\d+) wrong\)", "Detail_Net_Lan"),
        R(@"round trip at rest (.+), while downloading (.+)", "Detail_Net_RoundTrip", m => [Latency(G(m, 1)), Latency(G(m, 2))]),
        // ——— graphics card ———
        R(@"ray-traced scene (\d+)x(\d+), (\d+) spheres, (\d+) bounces, on (.+)", "Detail_Gpu_Render"),
        R(@"([\d,.]+) MPixel/s \(Mazesta's own scene, not a commercial score\)", "Detail_Gpu_MPixel"),
        R(@"each of (\d+) batches computed twice and all ([\d,]+) results compared on the card: (\d+) differed", "Detail_Gpu_Twice"),
        R(@"VRAM pattern test on (.+)", "Detail_Gpu_Vram"),
        R(@"tested=(\d+) MiB in (\d+) buffers", "Detail_Gpu_VramTested"),
        R(@"the driver refused more VRAM after (\d+) buffers \(the part it granted was tested\)", "Detail_Gpu_VramRefused"),
        R(@"GPU error during (?:the run|rendering|the VRAM test|the visual test): The GPU was lost during the run \(device removed: (.+)\)\.", "Detail_Gpu_Lost"),
        R(@"GPU error during (?:the run|rendering|the VRAM test|the visual test): (.+)", "Detail_Gpu_Error", tail: 1),
        R(@"(DirectX Raytracing|Direct3D 12 \+ ray tracing|Direct3D 12) Persian garden drawn at (\d+)x(\d+) \(window (\d+)x(\d+)\) on (.+)", "Detail_Gpu_Scene"),
        R(@"([\d,]+) triangles in ([\d,]+) objects, centre model '(.+)'", "Detail_Gpu_SceneModel"),
        R(@"GPU temperature scene drawn at (\d+)x(\d+) \(window (\d+)x(\d+)\) on (.+), the gate of ([\d,]+) triangles into a float frame", "Detail_Gpu_Gate"),
        R(@"(?:Shamseh fur|GPU temperature) scene drawn at (\d+)x(\d+) \(window (\d+)x(\d+)\) on (.+), (\d+) (?:aurora|velvet) layers and (\d+) fur layers into a (?:float|16-bit) frame", "Detail_Gpu_Shamseh"),
        R(@"ray traced: camera ray, a shadow ray to the moon and to each of (\d+) lamps in reach, reflections and refraction up to 4 bounces", "Detail_Gpu_SceneRays"),
        R(@"ray traced: camera ray, a shadow ray to the sun or the moon and to each of (\d+) lamps in reach once they are lit, reflections and refraction up to 4 bounces", "Detail_Gpu_SceneRaysDay"),
        R(@"load level (\d+): ([\d.]+) M triangles · ([\d,]+) objects · (\d+) lamps · (?:ray-traced shadows \((\d+) a light\) and reflections|shadows (\d+))(?: · MSAA (\d+)×)?(?: · pool reflection 1/(\d+))?", "Detail_Gpu_SceneLoadLine", m => [G(m, 1), SceneWork(m)]),
        R(@"load level (\d+): (.+)", "Detail_Gpu_SceneLoad", tail: 2),
        R(@"([\d,.]+) FPS average", "Detail_Gpu_FpsAvg"),
        R(@"([\d,.]+) FPS lowest half-second", "Detail_Gpu_FpsLow"),
        R(@"the test window was closed before the time was up", "Detail_Gpu_WindowClosed"),
        R(@"([\d,.]+) FPS highest half-second", "Detail_Gpu_FpsHigh"),
        R(@"hot spot above core at the peak (-?[\d.]+)°C, on average (-?[\d.]+)°C", "Detail_Gpu_HotGap"),
        R(@"check frame (\d+) differs from the first one \(same scene, same moment\)", "Detail_Gpu_CheckDiffers"),
        R(@"the final check frame differs from the first one", "Detail_Gpu_FinalDiffers"),
        // ——— what the processor and the RAM did during a graphics run, and what Mazesta itself cost ———
        R(@"peak core clock ([\d.]+) MHz", "Detail_Cpu_PeakCoreClock"),
        R(@"CPU clock peak ([\d.]+) MHz", "Detail_Cpu_ClockPeak"),
        R(@"CPU clock avg ([\d.]+) MHz", "Detail_Cpu_ClockAvg"),
        R(@"CPU load avg ([\d.]+) %", "Detail_Cpu_LoadAvg"),
        R(@"CPU power peak ([\d.]+) W", "Detail_Cpu_PowerPeak"),
        R(@"RAM speed (\d+) MT/s", "Detail_Ram_Speed"),
        R(@"RAM CAS latency \(profile at that speed\) (\d+) CL", "Detail_Ram_Cas"),
        R(@"Mazesta's own load: processor ([\d.]+) cores busy on average \(peak ([\d.]+); (\d+) % of the whole processor\), RAM (\d+) MB on average \(peak (\d+) MB\)", "Detail_Footprint"),
        // ——— the AI test and the internet-speed test ———
        R(@"DirectML (\d+)x\d+x\d+ matrix multiply \(GEMM for FP32/FP16, integer matmul for INT8\), DirectML feature level (\S+)", "Detail_Ai_Method"),
        R(@"((?:Fp32|Fp16|Int8) [\d.]+ (?:TFLOPS|TOPS)(?:, (?:Fp32|Fp16|Int8) [\d.]+ (?:TFLOPS|TOPS))*) \(Mazesta's DirectML matrix multiply, not a commercial score\)", "Detail_Ai_Numbers", m => [G(m, 1).Replace("Fp", "FP", StringComparison.Ordinal).Replace("Int8", "INT8", StringComparison.Ordinal)]),
        R(@"result checked against the CPU on a sample, not in full: (\d+) of (\d+) entries \(one whole row and (\d+) scattered, seed (\d+)\) at ((?:FP32|FP16|INT8)(?:, (?:FP32|FP16|INT8))*), integers exact and floats within the rounding bound", "Detail_Ai_Checked"),
        R(@"on ((?:NVIDIA|AMD|Radeon|Intel|GeForce|Arc) .+)", "Detail_Gpu_On"),
        R(@"HTTPS to (\S+), (\d+) parallel streams, (\d+) s down then (\d+) s up", "Detail_Net_Https"),
        R(@"ICMP to (\S+) \((\d+) echoes\)", "Detail_Net_IcmpEchoes"),
        R(@"(\d+) MB transferred", "Detail_Net_Transferred"),
        // ——— Windows' own tools ———
        R(@"(sfc\.exe|dism\.exe) (.+): (Healthy|Repaired|Damaged|Unknown) \(exit code (-?\d+)\)", "Detail_Win_Tool", m => [G(m, 1), G(m, 2), Loc.Get("Detail_Win_" + G(m, 3)), G(m, 4)]),
    ]);

    /// <summary>A key measured figure of a run, for the big numbers at the top of a result: what it is, its value with the unit, and a note (the average beside a highest).</summary>
    public sealed record DetailFigure(string Name, string Value, string? Note);
    public sealed record DetailView(IReadOnlyList<DetailFigure> Figures, IReadOnlyList<DetailLine> Lines);

    /// <summary>The order the key figures stand in: the heat, clock and power of the part under test first, then the frame rate, then the rest.</summary>
    private static readonly string[] FigureOrder = ["GPU temperature", "GPU core", "GPU hot spot", "VRAM temperature", "GPU clock", "GPU power", "GPU load", "fps avg", "fps low", "bandwidth", "GPU memory clock", "memory controller load", "CPU temperature", "CPU core clock", "CPU package power", "CPU load", "VRAM in use"];

    /// <summary>The detail as the page shows it: the figures that matter (a measured highest or average) apart, and every other line as <see cref="Lines"/> words it.</summary>
    public static DetailView View(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail)) return new([], []);
        string all = detail.Trim();
        if (Whole.Value.Any(r => r.Pattern.IsMatch(all))) return new([], Lines(detail));
        var figures = new List<(int Rank, DetailFigure Figure)>(); var lines = new List<DetailLine>();
        foreach (var part in Split(all)) { if (Figure(part) is { } f) figures.Add(f); else lines.AddRange(Line(part)); }
        return new([.. figures.OrderBy(f => f.Rank).Select(f => f.Figure)], lines);
    }

    private static (int, DetailFigure)? Figure(string part)
    {
        if (Stat().Match(part) is { Success: true } s && Labels.TryGetValue(s.Groups[1].Value, out var label) && Array.IndexOf(FigureOrder, s.Groups[1].Value) is var rank and >= 0)
        {
            string unit = s.Groups[3].Value.Trim(); bool max = s.Groups[4].Success;
            return (rank, new(Loc.Format(max ? "Detail_Fig_Max" : "Detail_Fig_Avg", Loc.Get(label)), $"{(max ? s.Groups[4].Value : s.Groups[2].Value)} {unit}", max ? Loc.Format("Detail_Fig_Note", s.Groups[2].Value, unit, s.Groups[5].Value) : null));
        }
        if (FpsAverage().Match(part) is { Success: true } a) return (Array.IndexOf(FigureOrder, "fps avg"), new(Loc.Get("Detail_Fig_FpsAvg"), a.Groups[1].Value + " FPS", null));
        if (FpsLowest().Match(part) is { Success: true } l) return (Array.IndexOf(FigureOrder, "fps low"), new(Loc.Get("Detail_Fig_FpsLow"), l.Groups[1].Value + " FPS", null));
        if (Bandwidth().Match(part) is { Success: true } b) return (Array.IndexOf(FigureOrder, "bandwidth"), new(Loc.Get("Detail_Fig_Bandwidth"), b.Groups[1].Value + " GB/s", null));
        return null;
    }

    private static string SceneWork(Match m)
    {
        var parts = new List<string> { Loc.Format("Detail_Work_Tri", G(m, 2), G(m, 3), G(m, 4)), G(m, 5).Length > 0 ? Loc.Format("Detail_Work_RtShadows", G(m, 5)) : Loc.Format("Detail_Work_Shadows", G(m, 6)) };
        if (G(m, 7).Length > 0) parts.Add(Loc.Format("Detail_Work_Msaa", G(m, 7)));
        if (G(m, 8).Length > 0) parts.Add(Loc.Format("Detail_Work_Pool", G(m, 8)));
        return string.Join(Loc.Get("Detail_ListComma"), parts);
    }

    public static IReadOnlyList<DetailLine> Lines(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail)) return [];
        string all = detail.Trim();
        foreach (var rule in Whole.Value) if (rule.Pattern.Match(all) is { Success: true } m) return [.. rule.Lines(m)];
        return [.. Split(all).SelectMany(Line)];
    }

    /// <summary>The parts of a detail: cut at "; ", but not inside brackets ("ran on 30 of 32 logical processors (P-cores 16/16 threads; …)").</summary>
    private static IEnumerable<string> Split(string detail)
    {
        int depth = 0, from = 0;
        for (int i = 0; i < detail.Length; i++)
        {
            if (detail[i] == '(') depth++; else if (detail[i] == ')') depth = Math.Max(0, depth - 1);
            else if (depth == 0 && detail[i] == ';' && i + 1 < detail.Length && detail[i + 1] == ' ') { if (detail[from..i].Trim() is { Length: > 0 } p) yield return p; from = i + 2; }
        }
        if (detail[from..].Trim().TrimEnd(';').Trim() is { Length: > 0 } last) yield return last;
    }

    private static IEnumerable<DetailLine> Line(string part)
    {
        // The power test runs a processor, a graphics and a RAM test at once and reports each part under its own name.
        if (Half().Match(part) is { Success: true } half)
        {
            yield return new(Loc.Format("Detail_Half", Loc.Get(half.Groups[1].Value switch { "CPU" => "Detail_Half_Cpu", "GPU" => "Detail_Half_Gpu", _ => "Detail_Half_Ram" }), Loc.Get("Test_Outcome_" + half.Groups[2].Value)), false);
            foreach (var l in Line(half.Groups[3].Value)) yield return l;
            yield break;
        }
        if (NvmeDuring().Match(part) is { Success: true } nvme)
        {
            yield return new(Loc.Get("Detail_Log_NvmeDuring"), false);
            yield return new(nvme.Groups[1].Value, true);
            yield break;
        }
        if (Known(part) is { } known) { yield return known; yield break; }
        foreach (var rule in Parts.Value) if (rule.Pattern.Match(part) is { Success: true } m) { foreach (var l in rule.Lines(m)) yield return l; yield break; }
        yield return new(part, true);
    }

    /// <summary>The parts every executor shares: a measured sensor, a count, the graphics load's own lines.</summary>
    private static DetailLine? Known(string part)
    {
        if (Stat().Match(part) is { Success: true } s && Labels.TryGetValue(s.Groups[1].Value, out var label))
        {
            string unit = s.Groups[3].Value.Trim();
            return new(s.Groups[4].Success ? Loc.Format("Detail_Stat_Max", Loc.Get(label), s.Groups[2].Value, s.Groups[4].Value, unit, s.Groups[5].Value)
                : Loc.Format("Detail_Stat", Loc.Get(label), s.Groups[2].Value, unit, s.Groups[5].Value), false);
        }
        if (Count().Match(part) is { Success: true } c && Counts.TryGetValue(c.Groups[1].Value, out var count)) return new(Loc.Format(count, c.Groups[2].Value), false);
        if (GpuStress().Match(part) is { Success: true } g) return new(Loc.Format("Detail_GpuStress", Loc.Get("Detail_Profile_" + g.Groups[1].Value), g.Groups[2].Value), false);
        if (Verified().Match(part) is { Success: true } v) return new(Loc.Format("Detail_GpuVerified", v.Groups[1].Value, v.Groups[2].Value), false);
        if (FrameRate().Match(part) is { Success: true } f) return new(Loc.Format("Detail_FrameRate", f.Groups[1].Value), false);
        if (NetMetric().Match(part) is { Success: true } n && NetName(n.Groups[1].Value) is { } name) return new(Loc.Format("Detail_Net_Metric", name, n.Groups[2].Value, n.Groups[3].Value), false);
        return null;
    }

    /// <summary>"P-cores 16/16 threads; E-cores 14/16 threads; groups 0: 32/32" in the user's words.</summary>
    private static string Coverage(string inner) => string.Join(Loc.Get("Detail_ListComma"), inner.Split("; ").Select(p =>
        CoverageCores().Match(p) is { Success: true } m ? Loc.Format(m.Groups[1].Value == "P" ? "Detail_Cpu_PCores" : "Detail_Cpu_ECores", m.Groups[2].Value, m.Groups[3].Value)
        : p.StartsWith("groups ", StringComparison.Ordinal) ? Loc.Format("Detail_Cpu_Groups", p[7..]) : p));

    /// <summary>"60 s and 60 s" as the user's language says it.</summary>
    private static string Seconds(string held) => string.Join(Loc.Get("Detail_And"), held.Split(" and ").Select(h => Loc.Format("Detail_SecondsOf", h.Replace(" s", "", StringComparison.Ordinal))));

    /// <summary>A latency summary ("mean 0.050 ms, P50 0.040, …, max 1.200 ms (n=1000)", "median 0.21 ms, P95 0.30 ms (n=40)"): its three English words.</summary>
    private static string Latency(string text) => text == "no requests" || text == "not measured" ? Loc.Get("Detail_NotMeasured")
        : Samples().Replace(text.Replace("mean ", Loc.Get("Detail_Word_Mean") + " ", StringComparison.Ordinal).Replace("median ", Loc.Get("Detail_Word_Median") + " ", StringComparison.Ordinal)
            .Replace("max ", Loc.Get("Detail_Word_Max") + " ", StringComparison.Ordinal), m => Loc.Format("Detail_Samples", m.Groups[1].Value));

    /// <summary>", wear 3%, 35 °C (max 50 °C), power-on 1200 h, uncorrected read/write errors 0/0" after a drive's name and status.</summary>
    private static string DriveFacts(string tail) => tail.Replace("replaced, pending or unreadable sectors ", Loc.Get("Detail_Word_BadSectors") + " ", StringComparison.Ordinal)
        .Replace(", ", Loc.Get("Detail_ListComma"), StringComparison.Ordinal).Replace("wear ", Loc.Get("Detail_Word_Wear") + " ", StringComparison.Ordinal)
        .Replace("(max ", "(" + Loc.Get("Detail_Word_Max") + " ", StringComparison.Ordinal).Replace("power-on ", Loc.Get("Detail_Word_PowerOn") + " ", StringComparison.Ordinal)
        .Replace("uncorrected read/write errors ", Loc.Get("Detail_Word_Uncorrected") + " ", StringComparison.Ordinal);

    /// <summary>An internet-speed number's name as the benchmark shows it ("score_gaming" is the metric Bench_Net_Score_Gaming), or null when there is none.</summary>
    private static string? NetName(string lower)
    {
        string key = "Bench_Net_" + (lower switch { "loadedping" => "LoadedPing", "dataused" => "DataUsed", _ => string.Join("_", lower.Split('_').Select(w => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w[1..])) });
        return Loc.Get(key) is var name && name != key ? name : null;
    }

    [GeneratedRegex(@"^(?:measured )?([A-Za-z ]+?) avg ([\d.]+)(%|°C| W| MB| MHz) (?:max ([\d.]+)(?:%|°C| W| MB| MHz) )?\(n=(\d+)\)$")] private static partial Regex Stat();
    [GeneratedRegex(@"^([a-z]+(?: [a-z]+)?)=([\d,]+)$")] private static partial Regex Count();
    [GeneratedRegex(@"^GPU (Steady|Variable|Pulse|Thermal) compute stress on (.+)$")] private static partial Regex GpuStress();
    [GeneratedRegex(@"^verified ([\d,]+) of ([\d,]+) thread results through chained dispatches \(a sample, not every thread\)$")] private static partial Regex Verified();
    [GeneratedRegex(@"^([\d,.]+) frame/s$")] private static partial Regex FrameRate();
    [GeneratedRegex(@"^([\d,.]+) FPS average$")] private static partial Regex FpsAverage();
    [GeneratedRegex(@"^([\d,.]+) FPS lowest half-second$")] private static partial Regex FpsLowest();
    [GeneratedRegex(@"^([\d,.]+) GB/s$")] private static partial Regex Bandwidth();
    [GeneratedRegex(@"^(CPU|GPU|RAM) \[(\w+)\]: (.+)$")] private static partial Regex Half();
    [GeneratedRegex(@"^NVMe health log during the test: (.+)$")] private static partial Regex NvmeDuring();
    [GeneratedRegex(@"^([a-z_]+) ([\d,.]+) ?(\S*)$")] private static partial Regex NetMetric();
    [GeneratedRegex(@"^(P|E)-cores (\d+)/(\d+) threads$")] private static partial Regex CoverageCores();
    [GeneratedRegex(@"(\S+) (\d+)/(\d+) chains over (\d+)/(\d+) blocks")] private static partial Regex SequenceGroup();
    [GeneratedRegex(@"(\w+) (\d+) unit\(s\), (\d+) wrong")] private static partial Regex DailyPhase();
    [GeneratedRegex(@"\(n=(\d+)\)")] private static partial Regex Samples();
}
