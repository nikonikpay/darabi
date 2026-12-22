using Xunit; using Mazesta.Desktop.Localization; using Mazesta.Desktop.Services;
namespace Mazesta.Desktop.Tests;

public class TestDetailTextTests
{
    // The line of the owner's own run (RTX 4070, steady GPU load), as the executor wrote it.
    private const string Gpu = "GPU Steady compute stress on NVIDIA GeForce RTX 4070; dispatches=21360; 6813 Gop/s integer; verified 2,734,080 of 44,795,166,720 thread results through chained dispatches (a sample, not every thread); measured GPU load avg 93.5% (n=11); GPU core avg 68.3°C max 72.0°C (n=11); GPU hot spot avg 87.2°C max 94.6°C (n=11); GPU power avg 176.3 W max 196.2 W (n=11)";

    [Fact] public void Every_heat_stop_is_worded_with_the_part_and_its_limit()
    {
        foreach (var s in Enum.GetValues<Mazesta.Core.Health.ThermalSensor>())
        {
            var line = Assert.Single(TestDetailText.Lines($"stopped by the temperature guard: {s} reached 111 °C (ceiling 110 °C)"));
            Assert.False(line.Latin); Assert.NotEqual("Thermal_" + s, Loc.Get("Thermal_" + s)); Assert.Contains(Loc.Get("Thermal_" + s), line.Text); Assert.Contains("110", line.Text);
        }
        Assert.False(Assert.Single(TestDetailText.Lines("stopped by the temperature guard: GpuVram reached 97 °C (limit 95 °C held)")).Latin);
    }

    [Fact] public void A_known_detail_becomes_one_worded_line_per_part_with_the_same_numbers()
    {
        var lines = TestDetailText.Lines(Gpu);
        Assert.Equal(8, lines.Count); Assert.All(lines, l => Assert.False(l.Latin));
        Assert.Equal(Loc.Format("Detail_GpuStress", Loc.Get("Detail_Profile_Steady"), "NVIDIA GeForce RTX 4070"), lines[0].Text);
        Assert.Equal(Loc.Format("Detail_Stat", Loc.Get("Detail_L_GpuLoad"), "93.5", "%", "11"), lines[4].Text);
        Assert.Equal(Loc.Format("Detail_Stat_Max", Loc.Get("Detail_L_GpuHotSpot"), "87.2", "94.6", "°C", "11"), lines[6].Text);
        Assert.Contains("44,795,166,720", lines[3].Text);
    }

    // The processor's matrix load, as its executor writes it (the sentence the owner saw untranslated), on a hybrid processor.
    [Fact] public void The_processor_tests_are_worded_too_and_a_bracket_s_semicolon_does_not_cut_a_part()
    {
        var lines = TestDetailText.Lines("matrix load 64x64, 4 fixed input sets, every product checked in full against a precomputed checksum; threads=24; iterations=18250; ran on 24 of 24 logical processors (P-cores 16/16 threads; E-cores 8/8 threads); 26.1 GFLOPS (FP64, scalar); measured CPU load avg 99.1% (n=30); CPU temperature avg 81.0°C max 88.0°C (n=30)");
        Assert.Equal(7, lines.Count); Assert.All(lines, l => Assert.False(l.Latin));
        Assert.Equal(Loc.Format("Detail_Cpu_Matrix", "64", "4"), lines[0].Text);
        Assert.Contains(Loc.Format("Detail_Cpu_PCores", "16", "16"), lines[3].Text); Assert.Contains(Loc.Format("Detail_Cpu_ECores", "8", "8"), lines[3].Text);
        Assert.Equal(Loc.Format("Detail_Rate_Gflops", "26.1", " (FP64, scalar)"), lines[4].Text);
    }

    [Fact] public void A_sentence_with_its_own_semicolon_is_one_line_and_somebody_else_s_message_follows_on_its_own()
    {
        var one = Assert.Single(TestDetailText.Lines("Only 512 MiB of free RAM is available above the OS reserve; at least 1024 MiB is needed."));
        Assert.False(one.Latin); Assert.Equal(Loc.Format("Detail_W_LittleRam", "512", "1024"), one.Text);
        var io = TestDetailText.Lines("I/O error while exercising the drive: The device is not ready.");
        Assert.Equal([false, true], io.Select(l => l.Latin)); Assert.Equal("The device is not ready.", io[1].Text);
    }

    [Fact] public void Every_drive_line_is_worded_with_the_drive_named()
    {
        var lines = TestDetailText.Lines("needs attention: WDC WD20PURZ (HDD, 2 TB, D:); WDC WD20PURZ (HDD, 2 TB, D:) S/N W2: Warning; drive C:\\; write 512.0 MB/s");
        Assert.All(lines, l => Assert.False(l.Latin));
        Assert.Equal([Loc.Format("Detail_Sto_DriveBad", "WDC WD20PURZ (HDD, 2 TB, D:)"), Loc.Format("Detail_Sto_Drive", "WDC WD20PURZ (HDD, 2 TB, D:) S/N W2", Loc.Get("Detail_Drive_Warning"), ""),
            Loc.Format("Detail_Sto_DriveAt", "C:\\"), Loc.Format("Detail_Sto_Write", "512.0")], lines.Select(l => l.Text));
    }

    [Fact] public void The_power_test_names_each_half_and_words_what_follows()
    {
        var lines = TestDetailText.Lines("CPU [Passed]: matrix load 64x64, 4 fixed input sets, every product checked in full against a precomputed checksum; threads=8; GPU [Failed]: GPU Steady compute stress on RTX 4070; dispatches=10");
        Assert.All(lines, l => Assert.False(l.Latin)); Assert.Equal(6, lines.Count);
        Assert.Equal(Loc.Format("Detail_Half", Loc.Get("Detail_Half_Cpu"), Loc.Get("Test_Outcome_Passed")), lines[0].Text);
        Assert.Equal(Loc.Format("Detail_Half", Loc.Get("Detail_Half_Gpu"), Loc.Get("Test_Outcome_Failed")), lines[3].Text);
    }

    /// <summary>What a failed test says is the line that matters most: worded, with every number kept.</summary>
    [Fact] public void A_wrong_word_in_the_RAM_is_worded_whatever_its_bits()
    {
        foreach (ulong read in new[] { 0xFFFF_FFFF_FFFF_FFFEUL, 0UL })   // one bit, and more bits than are listed
        {
            var line = Assert.Single(TestDetailText.Lines(new Mazesta.Diagnostics.Memory.MemoryFault(12, 0x1F40, ulong.MaxValue, read, "fill random, round 2", DateTimeOffset.UnixEpoch).ToString()));
            Assert.False(line.Latin, line.Text); Assert.Contains("768", line.Text); Assert.Contains("1F40", line.Text); Assert.Contains(read.ToString("X16"), line.Text); Assert.Contains("fill random, round 2", line.Text);
        }
    }

    [Theory]
    [InlineData("RAM [Inconclusive]: RAM sequence test, preset 'bandwidth'; tested=37504 MiB; held=37504 MiB; rounds=0 (no whole round as written); incomplete: 4 of 6 steps ran to their end, nothing was checked; groups: bandwidth 1/1 chains over 586/586 blocks, quick 2/3 chains over 10/586 blocks (too little time for the whole RAM in every chain: each took 640 MiB in turn); short check only: no error seen in the chosen time, the main profile was not completed; 60 to 120 minutes are recommended for a deeper check; 32 sweeps, 16 checks, ~7.4 GB/s of sweeps; 0 wrong word(s), 0 wrong bit(s)")]
    [InlineData("RAM sequence test, preset 'all'; rounds=3 (first whole round done at 61 s); incomplete: 4 of 6 steps ran to their end; groups: heat 1/1 chains over 5/5 blocks")]
    [InlineData("RAM pattern test; passes=12 of 23 patterns (incomplete: not every pattern and algorithm ran; a longer run covers them all)")]
    [InlineData("RAM load and let-go cycles; 1 of 2 cycles of 45 s ran to a normal exit of their own process; largest 1024 MiB; 3 full checks; 4 wrong word(s); process failure (not a data error): cycle 2 ended with exit code -1073741819 (0xC0000005) in phase 'free'; a processor calculation gave another result for the same input during 'fill'; cycle 1: exit 0, cycle 2: exit -1073741819; this is the exit of the test's own worker process, not of this program")]
    [InlineData("3 block(s) computed a wrong result; errors per lane 0:1 1:0 2:2 3:0; first wrong block on thread 7, lanes 0,2; first wrong block on thread 9; first wrong transform: thread 3, N=4096; first wrong product: thread 3, input set 1, 5 cell(s) differ from a recomputation")]
    [InlineData("single-core cycling over 16 physical cores, 1.5 s each, variable load, matrix 64x64, 4 at a time; the FFT disagrees with a direct DFT by 1E-05 (relative) before the load started")]
    [InlineData("incomplete: 2 of the 5 systems were solved and verified; iteration 2: 3 value(s) of a matrix held in RAM changed while it waited its turn; iteration 3: a zero pivot - the factorisation broke down; iteration 4: residual 17.2 is above HPL's bound of 16; iteration 5: the solution differs from iteration 1 (same system, same operations)")]
    [InlineData("Everyday-use test; cycle 0.3 min, 1 whole cycle(s) in 0.3 min; Bursts 44 unit(s), 0 wrong, Idle 0 unit(s), 0 wrong, Light 6014 unit(s), 0 wrong, Spikes 15063 unit(s), 0 wrong, Everyday 8 unit(s), 0 wrong; bursts reached 5 of 16 cores; 0 wake(s) from idle; Windows would not pin bursts to core(s) 3, 4; wrong results on core(s) 2 ×1, 5 ×3")]
    [InlineData("cpu.cycle stage cycle, preset 'transient', 30 s per stage; cpu.vector:width=avx2: Passed, 0 error(s), 3 run(s) of ≤30 s; cpu.vector:width=avx512: skipped (not supported here); cpu.fft: not reached")]
    [InlineData("path tracing, 1280x720 progressive, on 32 thread(s), 45 s per renderer; own: 5.98 Mrays/s, tiles compared=14976, differing=0; embree: 14.30 Mrays/s, tiles compared=0, differing=0 (too short for one tile to be drawn twice); own-off: AVX-512 off in a process of its own, check picture 0123456789ABCDEF equal before and after, 4.20 Mrays/s")]
    [InlineData("the blast wave itself is not solved (its front follows Sedov and Taylor and pushes the gas on the ground); time solving: advection 40 %, pressure 48 %, forces, burning and the rest 11 %; time solving: sorting particles 6 %, density and forces 91 %, moving and the rest 3 %; solved repeatedly from the same start and compared bit for bit after 100 steps; repeats compared=1; errors=0; the run was too short to solve it twice")]
    [InlineData("237.9 FPS highest half-second; hot spot above core at the peak 11.4°C, on average 10.9°C; check frame 4 differs from the first one (same scene, same moment); the final check frame differs from the first one")]
    [InlineData("everyday drive use; 3 round(s); 900 verified mixed request(s) 4 KiB-1 MiB, 70/30 read/write, latency mean 0.050 ms, P50 0.040, max 1.200 ms (n=900); 256 MiB copied through the file system and read back uncached; 60 small files written, read and deleted; slowest wake from idle 12.3 ms; 0 request(s) over 500 ms")]
    [InlineData("read 10.0 of 931.5 GiB (1.1 %) straight from the device, 180 MB/s; 2 bad sector(s) at 100 MiB, 120 MiB; 4 read(s) over 500 ms (slowest 900 ms); stopped before the end of the drive; stopped after 100 bad sectors")]
    [InlineData("sustained sequential write of 8192 MiB in 256 MiB slices, unbuffered write-through: first 3000 MB/s, fell after 5.5 GiB (write cache) to 900 MB/s, slowest slice 700 MB/s, overall 1500 MB/s; read back 3200 MB/s, every byte checked")]
    [InlineData("sustained sequential write of 8192 MiB in 256 MiB slices, unbuffered write-through: first 3000 MB/s, no lasting drop (the cache, if any, is larger than this write), slowest slice 700 MB/s, overall 1500 MB/s; read back 3200 MB/s, every byte checked")]
    [InlineData("sustained sequential write of 227 MiB in 256 MiB slices, unbuffered write-through: too short for the speed of one slice, overall 77 MB/s")]
    public void No_line_of_a_test_is_left_in_the_executor_s_English(string detail)
    {
        var lines = TestDetailText.Lines(detail);
        Assert.All(lines, l => { Assert.False(l.Latin, l.Text); Assert.DoesNotContain("{", l.Text); Assert.DoesNotContain("Detail_", l.Text); });
    }

    /// <summary>A technical description, or a sentence with too many forms, follows its worded line as it was written.</summary>
    [Theory]
    [InlineData("lattice Boltzmann wind tunnel 384x192x192 (D3Q19, single precision), AVX2, 32 threads")]
    [InlineData("cpu.vector:width=avx2: Failed, 2 error(s), 3 run(s) of ≤30 s (blocks=3; first wrong block on thread 1)")]
    [InlineData("first wrong result in phase Bursts: core 3")]
    [InlineData("first wrong block in the hash stage, thread 3: the hash of the input differs")]
    [InlineData("own-off: The render process with AVX-512 off gave no answer in time and was ended.")]
    public void A_technical_description_follows_a_worded_line(string part)
    {
        var lines = TestDetailText.Lines(part); Assert.Equal([false, true], lines.Select(l => l.Latin)); Assert.DoesNotContain("{", lines[0].Text); Assert.DoesNotContain("Detail_", lines[0].Text);
    }

    [Fact] public void A_part_that_is_not_recognised_is_kept_as_written_on_its_own_line()
    {
        var lines = TestDetailText.Lines("radix-2 complex FFT, N=1024; threads=24; something new avg 3.0 kPa (n=2)");
        Assert.Equal([true, false, true], lines.Select(l => l.Latin)); Assert.Equal("radix-2 complex FFT, N=1024", lines[0].Text); Assert.Equal("something new avg 3.0 kPa (n=2)", lines[2].Text);
        Assert.Empty(TestDetailText.Lines(null)); Assert.Empty(TestDetailText.Lines("  "));
    }
    // The garden scene test as the owner's RTX 3090 run wrote it: every part is worded, and the heat, clock, power and load stand apart as figures, the hot spot among them.
    private const string Scene = "Direct3D 12 + ray tracing Persian garden drawn at 1920x1080 (window 2560x1440) on NVIDIA GeForce RTX 3090; 9,497,180 triangles in 20,524 objects, centre model 'Mazesta logo'; load level 3: 9.50 M triangles · 20,524 objects · 59 lamps · ray-traced shadows (2 a light) and reflections · MSAA 4×; frames=658; 32.8 FPS average; 26.6 FPS lowest half-second; check frames=7; measured GPU load avg 82.9% (n=44); GPU power avg 216.1 W max 244.6 W (n=44); GPU temperature avg 63.9°C max 67.0°C (n=44); GPU hot spot avg 76.8°C max 80.2°C (n=44); GPU clock avg 1850.5 MHz max 1875.0 MHz (n=44); GPU memory clock avg 9752.0 MHz max 9752.0 MHz (n=44); CPU clock peak 4500 MHz; CPU clock avg 339 MHz; CPU load avg 9 %; CPU power peak 87 W; RAM speed 2133 MT/s; RAM CAS latency (profile at that speed) 15 CL; Mazesta's own load: processor 0.4 cores busy on average (peak 3.9; 1 % of the whole processor), RAM 1872 MB on average (peak 1901 MB)";

    [Fact] public void A_scene_result_has_no_untranslated_line_and_its_key_figures_come_first_with_the_highest_values()
    {
        var view = TestDetailText.View(Scene);
        Assert.All(view.Lines, l => Assert.False(l.Latin, l.Text));
        Assert.Equal(["67.0 °C", "80.2 °C", "1875.0 MHz", "244.6 W", "82.9 %", "32.8 FPS", "26.6 FPS", "9752.0 MHz"], view.Figures.Select(f => f.Value));
        Assert.Equal(Loc.Format("Detail_Fig_Max", Loc.Get("Detail_L_GpuHotSpot")), view.Figures[1].Name);
        Assert.Equal(Loc.Format("Detail_Fig_Note", "76.8", "°C", "44"), view.Figures[1].Note);
        Assert.Contains(view.Lines, l => l.Text == Loc.Format("Detail_Cpu_ClockPeak", "4500"));
        Assert.DoesNotContain(view.Lines, l => l.Text.Contains("M triangles"));
    }

    [Fact] public void A_detail_without_stats_has_no_figures_and_the_same_lines_as_before()
    {
        var view = TestDetailText.View("RAM pattern test; tested=1,024 MiB");
        Assert.Empty(view.Figures); Assert.Equal(TestDetailText.Lines("RAM pattern test; tested=1,024 MiB").Select(l => l.Text), view.Lines.Select(l => l.Text));
        Assert.Empty(TestDetailText.View(null).Figures);
    }

    // The gpu.ai check line of the owner's RTX 3090 run: said in the user's language with the same numbers, not left as English.
    [Fact] public void The_ai_test_s_result_check_is_worded()
    {
        var line = Assert.Single(TestDetailText.Lines("result checked against the CPU on a sample, not in full: 4352 of 16777216 entries (one whole row and 256 scattered, seed 1875899229) at FP32, FP16, INT8, integers exact and floats within the rounding bound"));
        Assert.False(line.Latin); Assert.Equal(Loc.Format("Detail_Ai_Checked", "4352", "16777216", "256", "1875899229", "FP32, FP16, INT8"), line.Text);
    }
}
