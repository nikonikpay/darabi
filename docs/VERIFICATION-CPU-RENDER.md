# CPU render benchmark: Intel against AMD (open)

Reported (v3 lists): Ryzen 9 9950X about 14.85 Mrays/s against Core Ultra 7 270K Plus about 9.04 (single thread 0.667 / 0.464); the owner also sees a
Ryzen 9 7900X above the 270K Plus. **The cause is not found yet.**

## Measuring
`dotnet publish tools/CpuRenderMeasure -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/CpuRenderMeasure`
then copy the folder to the machine, close other programs and run `CpuRenderMeasure.exe` (no .NET and no admin needed). The report is written beside it.
The benchmark's own renderer and scene on a fixed work (1280x720, same seeds, 20 passes on all threads, 1 on one), 3 s warm-up, 3 runs.
On a hybrid processor it also runs P cores only, E cores only and one thread on each kind, with load and effective clock of each kind;
on an AVX-512 processor it repeats with the JIT's AVX-512 switched off.

## Measured on a Ryzen 9 3950X (some background load)
| | Mrays/s, median [min-max] |
|---|---|
| all threads, no preview | 6.664 [6.472-6.703] |
| all threads, with preview | 6.643 [6.593-6.820] |
| one thread | 0.319 [0.318-0.321] |

- The preview window has no effect outside the run-to-run spread; it is unchanged.
- Lamp points too near to be asked: 148 against 101,882,516 rays (0.00015 %). Fixed (v4), but it explains nothing.
- 5.527 rays a sample at every thread count: the ratio of two processors in Mrays/s is their ratio in samples/s.

## Not verified
No run on the 270K Plus, 9950X or 7900X: the P/E and AVX-512 parts of the tool have never run. Hypotheses to test with it: thread placement on
Intel; the code the JIT makes with AVX-512 on AMD; memory latency on the trees and textures (the tool does not measure this one).
In the published app only the render *test* was run after the change (`--selftest=tests20:cpu.render`: passed, 7488 tiles compared, 0 differing,
6.67 Mrays/s); the benchmark itself and its v4 record were not run there. If the AVX-512-off section's header still says `AVX-512 True`, the switch
did not take and that section proves nothing.
