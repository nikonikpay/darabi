# Handoff 2026-12: CPU benchmark accuracy across CPUs (render, explosion, the rest)

Branch `slice-16/crm-acc-offline`. The user (replies in Persian, rules in `AGENTS.md`/`CLAUDE.md`) is moving the work between machines with
different CPUs. This file says what is known, what is untrusted, what is not done, and how to continue on the next machine.

## Goal

Make the CPU benchmarks agree with real renderers across Intel and AMD, and then fix whatever else is skewed.
Reference ratios 9950X / 270K Plus measured by the user in real programs: Corona 10 = 1.08, V-Ray = 1.17 (49700 / 42600).
Our own render engine says 1.67 (1.19 with AVX-512 off); Embree 4.5.0 says 1.28.

## What is established (the render)

Cause of the AMD over-rating in our own engine: the .NET JIT emits AVX-512 code on Zen 4/5 (none on Intel desktop 12th–15th gen,
Zen 2/3), which our scalar BVH tracer benefits from far more than a real renderer would. Embree is the reference. Full story and the
Embree integration: `docs/EMBREE-REFERENCE.md`, run files in `docs/cpu-render-runs/`.

Embree / own-engine ratio, all threads, same scene, same work:

| CPU | AVX-512 | own (Mrays/s) | Embree (Mrays/s) | Embree / own |
|---|---|---|---|---|
| Core Ultra 7 270K Plus | no | see file | see file | 2.36 |
| i9-13900K (32 thr) | no | 7.79 | 19.47 | 2.50 (1 thread: 0.408 vs 1.024 = 2.51) |
| i5-12600K (16 thr) | no | 32.48 s run | 12.54 s run | 2.59 (partial, 1 run, see below) |
| Ryzen 9 9950X | yes | see file | see file | see file |

So for CPUs without AVX-512 one factor of about 2.4–2.6 (±6 %) turns the own-engine number into the Embree-like number. On a CPU
without AVX-512 the own-engine number already *is* the "AVX-512 off" number.

## Other CPU benchmarks on the 13900K (valid; the log files were overwritten, so only these values survive)

cpu.single 2.00 GFLOPS, cpu.multi 31.44 GFLOPS, render 0.41 (1 thread) / 8.01 Mrays/s (all), 7-Zip 210,368 MIPS,
STREAM Triad 77.36 GB/s (DDR5-6000, 2 channels). Water: 32 threads, median block 1.766 Gpairs/s (205 s). Explosion on the 13900K was
never read back. None of these were yet compared with the published lists (they live on the shop site, not in the repo).

## The 12600K session: what is NOT trustworthy

The i5-12600K (12 P + 4 E, 16 logical) was measured in an elevated PowerShell window started with `Start-Process -Verb RunAs`.
After the first render run Windows put the work on the E cores only (P cores at 3–4 % load, E cores at 100 %), so everything from that
session is far too low. Evidence: 7-Zip 18,777 MIPS (13900K 210,368), 16-thread FP64 2.07 GFLOPS (13900K 31.44), render 0.59 Mrays/s on
16 threads while "P only" alone gives 2.64.

* `docs/cpu-render-runs/cpu-render-12600K-THROTTLED-do-not-use.txt` – the throttled render run (old tool build, no Embree).
* `docs/cpu-bench-runs/12600K-SUSPECT-quick-benchmarks.txt`, `12600K-SUSPECT-blast-water.txt` – 7-Zip, GFLOPS, memory, render, explosion
  (7.14 MCUPS, 16 threads, 362 s) and water (0.76 Gpairs/s, 467 s). **Do not use these numbers.** The only trustworthy bits: the P-only
  render (2.640 Mrays/s at 4500 MHz) and STREAM Triad 26.3 GB/s (memory bound, not clock bound).
* `docs/cpu-render-runs/cpu-render-12600K-partial-own-and-embree.txt` – valid but cut after one run: own 32.48 s, Embree 12.54 s.
  Launched **non-elevated from a background shell with no window**, all 16 logical processors at 100 %.

Untested theory: Windows efficiency mode / power throttling for a process whose window is hidden or minimized. A background launch
with no window worked. Still to confirm on a machine where it happens: is it EcoQoS, and does `SetProcessInformation(ProcessPowerThrottling)`
with the throttling disabled (or `Process.PriorityClass = High`) in the self-test fix it. If it is the app's own `--selftest` run that
gets throttled, users who start a test and minimize the window would see wrong scores: worth fixing in the app itself, not only in the
test script.

## Harness pitfalls found this session

* `Start-Process ... -Wait` on `Mazesta-Admin.exe --selftest=...` does not return while `MazestaTray.exe` (which the app starts again)
  is alive, so the script hangs after the log says DONE. Kill `MazestaTray` after DONE, or wait for the log and not the process.
* The self-test log is written only at the end of the whole list, so a monitor must watch for `DONE` in the log.
* Non-elevated shells cannot kill the elevated app; use an elevated hidden helper script.
* Bash on Windows turns `/getactivescheme` into a path; use PowerShell for `powercfg`.
* Run the render tool as `CpuRenderMeasure.exe 3 20` from `tools/CpuRenderMeasure/bin/Release/net10.0-windows/` (the build with Embree, with
  `Redist\embree4.dll`). The copy in `artifacts/CpuRenderMeasure/` is an old build without Embree.
* The 12600K machine had **no .NET SDK installed**, so nothing could be built or tested there.

## Uncommitted-looking work that is in this commit but NOT built or tested

The checkup's power-limit finding was rewritten at the user's request (screenshot of «محدودیت توان فعال»):

* Power above Intel's Maximum Turbo Power is good, especially when the test temperature stays under 95 °C (`PowerAboveSpec`; hot case `PowerAboveSpecHot`).
* Power at Intel's default range on Core i7/i9 (and Ultra 7/9) says the CPU can take more power when the temperature is controlled
  (13900K: default 253 W gives P-cores about 4.9 GHz, more power about 5.5 GHz): `PowerAtTurboSpecRoom`, `PowerAtBaseSpecRoom`.
* i5/i3: the default is enough (`PowerAtTurboSpecEnough`).
* Code: `src/Mazesta.Core/Health/Checkup/CpuCheck.cs` (`PowerLimit`), hints in `Finding.cs`, strings in both resx and `demo-strings.json`,
  tests in `tests/Mazesta.Core.Tests/CheckupTests.cs`.

**First thing on a machine with the SDK:** `dotnet test tests/Mazesta.Core.Tests -c Release --filter FullyQualifiedName~Checkup`, then the
other test projects (search them for `FindingHint`), and fix whatever breaks. It was written and read through, never compiled.

## Still to do (in this order, separate commits)

1. **Check the explosion** (user's suspicion: on the site's list the 270K is far above the 9950X and close to the 9985WX, while water
   looks right). Facts so far: the pressure solve is deliberately memory-bandwidth-bound (owner's choice); the 9985WX on the site had only
   4 of 8 memory channels filled and was measured on version 4 only; `PinnedCrew.OnePerCore()` gives one thread per physical core, the
   default is all logical processors. Measure on a clean machine: explosion at 1, 8 P, all-P, all threads; compute MCUPS per thread and
   per GB/s, then decide. Do not change anything before that.
2. Check the other CPU benchmarks against real programs: 7-Zip against `7zr b`, GFLOPS against a Linpack-type reference, and against
   the published lists (look the list values up; do not recall them).
3. **Three render modes** the user asked for: Embree, own engine with AVX on, own engine with AVX off. A run measures all three and
   records all three; the user can pick one; the default is all three; the comparison list gets three columns. Design (from review):
   an `engine` option whose default (own, AVX on) stays out of the record key via `Unchanged` so v3 lists survive; Embree and own-AVX-off
   get lists of their own; "all" fans out to three records; the UI joins the three tables on part name in
   `src/Mazesta.App/wwwroot/js/pages/benchmarks.js`; "AVX off" needs a child process with `DOTNET_EnableAVX512F=0` and a check that
   `Avx512F.IsSupported` is false in the child; Embree DLLs must be added to publish (`CopyToPublishDirectory`, `tools/publish-single.ps1`);
   Embree not loadable shows an "unavailable" column. Tell the user "all three" takes about 3 minutes per render benchmark.
4. **Estimates** for CPUs that have no AVX-512 and no tests: own-off = own; Zen 4/5 own-off ≈ own ÷ 1.40; Embree ≈ own × 2.4–2.6 (state ±6 %).
   Stored apart from real runs, tagged "estimated" in both resx and `demo-strings.json`, dropped automatically once a real run exists.
5. Rebuild the installer. The installed app (0.15.24+131ab80) lacks the overlay fix.
6. More CPUs from the user (3950X, others): run the render tool and the quick benchmarks, **non-elevated and windowless**, and add the files here.

## How to continue on the next machine

1. `git pull` this branch. Install the .NET 10 SDK if `dotnet --list-sdks` is empty (`global.json` asks for 10.0.400).
2. Build, run the Checkup tests (above), fix, commit.
3. Close `Mazesta`, `MazestaTray`, `OpenRGB` before measuring; the machine must be idle.
4. Render: `tools\CpuRenderMeasure\bin\Release\net10.0-windows\CpuRenderMeasure.exe 3 20 > out.txt` started with no window and not minimized;
   while it runs, check that every logical processor shows ~100 % (if P cores sit idle, the run is throttled: discard it).
5. Other benchmarks: `Mazesta-Admin.exe --selftest=bench:bench.cpu.single,bench.cpu.multi,bench.cpu.7zip,bench.memory,bench.cpu.render.single,bench.cpu.render.multi`,
   then `--selftest=bench:bench.cpu.blast,bench.cpu.water` (about 12 minutes on a 13900K, 15 on a 12600K). Logs:
   `src/Mazesta.App/bin/Release/net10.0-windows/Data/logs/selftest-bench-*.txt`; copy them into `docs/cpu-bench-runs/<CPU>-*.txt` at once because the next run overwrites them.
6. Never press «اشتراک» or «ارسال به سایت»; release notes never name OpenRGB or LibreHardwareMonitor; commit and push after each change, never to `main`.

## Update 2026-12-10 (3950X session): items 3 and 4 above are built

* **Three render modes** (`CpuRenderBenchmark`, option `engine`: `all` default, `own`, `own-off`, `embree`). The runner (`BenchmarkRunner.Split`) turns the default into three jobs, so each
  engine has its own run, record and list. `own` is left out of the record key (`BenchmarkRecords.Unchanged`), so every v3 record and list is still its own. `own-off` on a processor
  with AVX-512 starts this exe again as `--cpu-render-child` with `DOTNET_EnableAVX512F=0` and fails the run unless the child says `avx512=False`; on a processor without AVX-512
  it is the plain run (that is the code AVX-512 off would run). Embree not loadable: the run is `Unsupported` ("unavailable"). Embree DLLs are copied to `Redist` by `tools/publish-single.ps1`.
* **Estimates** (`RenderEstimates`): only for families whose AVX-512 state is known (Zen 4/5: own-off = own / 1.396 (all threads) or 1.40 (one); Zen 1-3, Intel 12th-14th gen, Core Ultra: own-off = own),
  Embree = own-off x 2.50 (all threads) or 2.37 (one), about 6 % either side. Built in memory when a list is read, tagged `Estimated`, never stored, dropped when a real entry exists. The site plugin
  (2.21.2, `add_render_estimates`) does the same when it rebuilds the lists. Zen 4 is assumed to behave like the measured Zen 5 (not verified).
* **Checked here (Ryzen 9 3950X, no AVX-512):** the published app's render benchmark ran all three and filed three records (own 0.250, own-off 0.261, Embree 0.610 Mrays/s, one thread);
  the child mode printed `avx512=False` and the reference check picture. **Not checked:** the child on a processor that really has AVX-512 (9950X), the "three engines" dialog by eye, the plugin on the live site.

## Update 2026-12-12 (13900K session): the explosion's skew is denormals

Read `docs/cpu-bench-runs/13900K-denormals.md` first; it answers item 1 above in large part.

* `bench.cpu.blast` v7 produces denormal floats that cost an E core about 5x and a P core 1.6x in the early steps (13 % over the full run, all threads). Flush-to-zero in the solver
  threads removes it. **Not applied:** it changes the workload (version 8, new list), the owner has to approve.
* Render on the 13900K repeats the earlier figures: own 7.74 / Embree 19.25 Mrays/s (tool), 8.00 / 20.63 (app, 60 s). One thread 0.39 / 0.98 (app).
* App run of blast and water on the 13900K (the value that was "never read back"): 17.49 MCUPS, 1.70 Gpairs/s.
* The owner's rule for the CPU tests: they must run on ordinary processors, from about the Core i9-9900K ("900 series") and Ryzen 7 1700X on; nothing may require AVX-512 or another
  recent instruction set. Checked by reading the code: render and water/explosion need none (AVX2 is used where present); flush-to-zero exists on every x64 processor.
* Next: 9950X with flush-to-zero (`CfdMeasure.exe 238 blast all` with the three lines of the denormals note added), then the owner's decision.


## Next: the 9950X, then the 270K Plus (flush-to-zero A/B, 2026-12-13)

No code editing is needed: `CfdMeasure` now takes `as-built|ftz|both` (the app itself is unchanged). On each machine, idle, `MazestaTray`/`OpenRGB` closed:

1. `git pull`, `dotnet build tools/CfdMeasure/CfdMeasure.csproj -c Release`
2. `tools\CfdMeasure\bin\Release\net10.0-windows\CfdMeasure.exe 238 blast all both` (the full run both ways, about 6 minutes) - this is the figure that decides.
3. `... CfdMeasure.exe 16 blast "1;1e;8;all" both` (early steps, shows the per-core cost; `1e` exists on hybrid processors only).
4. Copy the `cfd-measure-*.txt` files beside the exe to `docs/cpu-bench-runs/<CPU>-ftz-*.txt`, commit, push.

The question to answer: with flush-to-zero, does the ratio 270K / 9950X in the explosion shrink (as-built site figures: 22.52 and 18.56 MCUPS)? Do not apply the change before that and the owner's yes.


## On the 270K Plus (do this first): the plain explosion beside ours (2026-12-13)

`tools/BlastSimple` is a second, ordinary explosion (stable fluids with fire, 80^3 stays in the cache, 224^3 lives in memory, plus a triad bandwidth figure). It is not in the app.
9950X: `docs/cpu-bench-runs/9950X-blast-simple.txt`. Close `MazestaTray`/`OpenRGB` and the VPN if the session allows, then:

1. Note the CPU name and the RAM (speed, modules).
2. `dotnet run -c Release --project tools/BlastSimple` (about 4 minutes); copy its `blast-simple-*.txt` to `docs/cpu-bench-runs/270K-blast-simple.txt`.
3. Ours, unchanged: `CfdMeasure.exe 238 blast all` twice, and `CfdMeasure.exe 16 blast "1;1e;8;e;cores;all"`.
4. Read: if 270K / 9950X on the small grid is near the render ratio (0.85-0.92) but well above it on the large grid and in ours, the lead is memory and our explosion measures what it was built
   to measure (the owner's choice: memory-bound); if the lead shows on the small grid too, something in the cores' handling of this work does it. Change nothing without the owner's yes.

Correction to the reset account of 2026-12-13: the 9:26 one is probably the SSD being moved between machines; 9:46 and about 10:25 happened on the 9950X under this work.

## 270K Plus measured (2026-12-13)

Numbers and comparison: `cpu-bench-runs/270K-blast.txt`, `270K-blast-simple.txt`.

- The plain explosion also has the 270K ahead per core (+7..28 %), equal to the 9950X on the large grid with all cores.
  Ours is 1.04..1.19 over the 9950X depending on which (noisy) 9950X run is taken. No rebuild proposed.
- Flush-to-zero: +42 % on the first 16 steps of the 270K, nothing over 238 steps. Not applied.
- Open, owner's decision: default threads = one per physical core instead of all. On the 9950X all 32 looked about
  10 % slower than 16 (short runs: 17.2 vs 19.1; full runs noisy). Re-measure there with the VPN off first:
  `CfdMeasure.exe 238 blast "cores;all"`, three times. The 270K has no SMT, so it is unaffected.

## Explosion off the app (2026-12-13, owner)

`bench.cpu.blast` and the `cpu.blast` stress test are no longer registered (nor in search, help, the assistant). The solver,
scene, `CpuCfdExecutor.Blast` / `CfdSceneBenchmark.Blast` factories, strings and record entry stay, for old saved results and
for redoing it later. The owner wants a scene that computes correctly, not a tuned one. Re-register in `DiagnosticsRegistration`.

## Lighter explosion as one file (2026-12-13)

`tools/BlastBench` (`dotnet publish tools/BlastBench -c Release -r win-x64 -o artifacts/BlastBench`): the same scene and solver at
scale 1.0 (208x192x144, 5.75 M cells, 240 steps, 60 pressure iterations), one exe, result in MCUPS. `BlastScene` takes a scale now;
its default (1.25) is the size the app used. 270K Plus, all 24 threads, VPN and tray running: 23.18 and 23.09 MCUPS
(59 s solving; advection 76 %, pressure 13 %, rest 11 %). Scale 1.25 through the same tool: 19.11 (135 s; 63/28/9), as before.
Not comparable between scales. 9950X (32 threads, 63 GB, one run, from the owner's screenshot; background load unknown): 25.62 MCUPS
(53.6 s; advection 73 %, pressure 14 %, rest 13 %), 1.11 of the 270K. Full size had the 270K ahead (19.3 against 15.6-18.6).

## Explosion back, light sizes and the readout (2026-12-13)

The explosion benchmark and stress test are on the app again. Both simulations have a `size` option: heavy (default, record keys and
versions unchanged) and light (explosion scale 1.0; water scale 0.8, round 6000 steps; records under `size=light`). `CfdReadout` draws
live figures into the scene window (O hides it), between blocks, outside the timed part. Selftest: `bench:bench.cpu.blast@size=light`.
270K Plus in the app: explosion 18.99 heavy, 23.10 light (BlastBench without a readout 23.18, 23.09); water 1.98 heavy, 2.03 light
Gpairs/s. Stress test light explosion, 40 s: passed. Water stress test and the 9950X: not run.

Later the same day: the readout moved to a column beside the picture (`CpuReadout`, shared with the CPU renderer and its stress test),
shows P-core and E-core threads apart, and the simulations default to light. 270K Plus: render (own engine) 7.74 and 7.70 Mrays/s
with the readout, 7.70 without. The water stress test and the single-thread render with the readout were not run.

## Professional size (2026-12-24)

Both simulations now default to `size=pro` (16.06 million cells; 1,222,382 particles), with records and lists of its own; heavy and light are
unchanged. Method, checks and scaling: `VERIFICATION-CFD.md`. Not run on a hybrid Intel processor or above 32 threads.
