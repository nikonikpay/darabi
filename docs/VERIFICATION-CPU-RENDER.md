# CPU render benchmark: Intel against AMD (open)

Hand-over for a session on another Windows: everything needed is in this file. Branch `slice-16/crm-acc-offline`. Talk to the owner in Persian.

Reported (v3 lists): Ryzen 9 9950X about 14.85 Mrays/s against Core Ultra 7 270K Plus about 9.04 (single thread 0.667 / 0.464); the owner also sees a
Ryzen 9 7900X above the 270K Plus, and saw 100 % total load on the 270K Plus. Puget's V-Ray and Blender CPU results show the two top parts only about
10 % and 1 % apart: an outside check, **not** a target to tune to. **The cause is not found yet.**

## Owner's decisions
- No brand factor and no hand re-ranking.
- The lamp-count fix is too small to matter, so the benchmark stays **v3**.
- Existing records and comparison lists must not be dropped (many of those processors cannot be measured again). If a real cause is found and fixed,
  the old numbers are to be carried over approximately, so that they stay close. This is a plan, nothing is built. The factor must come from the
  measured effect of that cause (old against new build, same machine, same sitting), the raw values kept and the carried ones marked as estimates.
  If the effect differs by processor family, one factor for all is wrong: say so and ask. AGENTS.md's "raise `Version` when the workload changes"
  would start the lists over, so settle this with the owner before changing the workload.

## Measuring (tomorrow: an Intel PC)
The tool is not committed (`artifacts/`, about 160 MB). Either copy `artifacts\CpuRenderMeasure` from the owner's PC, or on the branch, with the
.NET 10 SDK (see BUILD.md):

    dotnet publish tools/CpuRenderMeasure -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o artifacts/CpuRenderMeasure
    artifacts\CpuRenderMeasure\CpuRenderMeasure.exe

Close other programs first; the exe needs no .NET and no admin; arguments `[runs=3] [passes=20]`. It draws the benchmark's own renderer and scene as
a fixed work (1280x720, same seeds, 20 passes on all threads, 1 on one), 3 s warm-up each. On a hybrid processor it also runs P cores only, E cores
only and one thread on each kind, with load and effective clock of each kind; on an AVX-512 processor it repeats with the JIT's AVX-512 switched off.

In the same sitting also:
1. Run the app's own "CPU render" benchmark, all threads and one thread, and note both Mrays/s (the app: `pwsh tools/publish.ps1`, or an installed one).
2. Note: `Get-CimInstance Win32_Processor | fl Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed`,
   `Get-CimInstance Win32_PhysicalMemory | ft Capacity,ConfiguredClockSpeed,PartNumber`, `powercfg /getactivescheme`, `winver` build, BIOS power limits if known.
3. Save the tool's `cpu-render-<machine>.txt` and these notes in `docs/cpu-render-runs/`, with `git rev-parse --short HEAD` of the build, commit and push.

## Reference: Ryzen 9 3950X (some background load, about 4.0 GHz on all cores)
32 threads, AVX-512 False, check hash `0E92CEBFA5335670`, 18,432,000 samples in 15.29 s (1.2056 MS/s).

| | Mrays/s, median [min-max] |
|---|---|
| all threads, no preview | 6.664 [6.472-6.703] |
| all threads, with preview | 6.643 [6.593-6.820] |
| one thread | 0.319 [0.318-0.321] |

- The preview window has no effect outside the run-to-run spread on this PC; it is unchanged.
- Lamp points too near to be asked: 148 against 101,882,516 rays (0.00015 %). No longer counted; it explains nothing.
- 5.527 rays a sample at every thread count: the ratio of two processors in Mrays/s is their ratio in samples/s.

## Reading the Intel result
| Seen | Points to |
|---|---|
| Tool all-threads well above the app's number | The app's harness: no real warm-up, the preview window, or Windows placing its threads differently |
| Tool and app agree | The renderer or the code the JIT makes for this core, not the harness |
| P only + E only far above all threads | Threads of the two kinds holding each other back or being placed badly |
| E only small, low load or clock | E cores not pulling their share (placement, power or heat limit) |
| 1 thread unpinned near the E figure, not the P one | A single thread lands on an E core |
| Rays/sample far from 5.527 | The work or the counting differs between machines: find out why before comparing |
| Check hash differs from the reference | Another floating-point result on this machine: note it, compare rays/sample |

Code facts for the harness rows: the app sets no process priority class and no power-throttling (EcoQoS) state; the render workers
(`ProgressiveRender.Run`) are Normal priority; only the app's main thread is AboveNormal. The benchmark draws just the small check picture before the
clock starts. Tiles come from a shared counter, samples are counted per finished tile. The tool is a console process, so it does not reproduce the
app's window and process conditions: that is what step 1 is for.

## Not verified
No run on the 270K Plus, 9950X or 7900X: the tool's P/E and AVX-512 parts have never run. Hypotheses: thread placement on Intel; the code the JIT
makes with AVX-512 on AMD; memory latency on the trees and textures (the tool does not measure this one). If the AVX-512-off section's header still
says `AVX-512 True`, the switch did not take and that section proves nothing.
In the published app only the render *test* was run after the counting change (`--selftest=tests20:cpu.render`: passed, 7488 tiles compared,
0 differing, 6.67 Mrays/s); the benchmark itself was not run there.
