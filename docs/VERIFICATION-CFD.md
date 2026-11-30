# Verification: the CPU fluid simulations (CFD)

Done on 2026-11-30 on one machine: AMD Ryzen 9 3950X (16 cores, 32 threads), 64 GB DDR4-2133 in two channels, Windows 11,
published builds of `9f1ea59` to `05374d1` (each figure below says which). **Not run on a Threadripper PRO 9985WX, on any AVX-512 processor, or on a machine with more than 64 logical
processors.** Every run checks itself: a small case on the chosen threads must give the same bits as on one thread, else it is Failed.

The wind-tunnel and PC-case simulations (lattice Boltzmann), their benchmarks (`7ba7ec5`) and tests (`3ff192a`), were removed on
2026-11-30 at the owner's wish; the code and its results are in git history up to `2260149`.

## What is simulated, and from where

| Row | Method | Sources / standard practice |
|---|---|---|
| `bench.cpu.blast`, `cpu.blast` explosion | Incompressible gas on a staggered grid of 192×240×152 (7.0 M cells, about 1.1 GB); the logo hangs over the charge as a solid body (no flow through its faces, its underside about 100 cells up, about 140 wide, 38 high, 32 deep; it does not move); combustion fuel → heat, soot, gas (divergence source); buoyancy, radiative cooling, vorticity confinement, two scales of noise; MacCormack advection of fuel, heat, soot and dust (velocity forward only: corrected too, the flow blew up, speeds past 40 cells a step within 220 steps); 60 Jacobi iterations; a charge, two smaller ones 9 and 22 steps after it, burning debris trails and ground dust; 40 rocks a charge (`1cf5583`): rigid spheres, 2-6 cells in radius, drawn as rough stones, under gravity and carried by the gas, bouncing off the floor, the logo's cells and one another (6 substeps, momentum shared by mass), leaving heat and soot behind while they burn; a new round every 240 steps; drawn at 1280×720 with the logo's mesh | [Houdini pyro](https://www.sidefx.com/docs/houdini/pyro/background.html) (same fields and step order); Feldman, O'Brien, Arikan, [Animating Suspended Particle Explosions, 2003](https://escholarship.org/uc/item/4jk7m50m); Fedkiw, Stam, Jensen 2001 (confinement) |
| `bench.cpu.water`, `cpu.water` water in the moving logo (`05374d1`) | Weakly compressible SPH, Wendland kernel, Tait equation of state, artificial viscosity; stable counting sort; logo about 485 particle spacings wide and 34 deep (1,241,578 particles when full), 60 % full at the start, a round jet at the top of each of its 5 parts pouring up to 80 %; the logo moves 6 spacings left and right once every 5000 steps, the water pushed the opposite way in the vessel's frame; drawn as one surface (sphere depths smoothed and shaded, with a faint wash of colour by speed; picture only) | standard WCSPH; screen-space fluid rendering |

The fire's colour is Planck's law through the CIE 1931 matching functions; at 2856 K it gives illuminant A's chromaticity
(x 0.4476, y 0.4075; [Wikipedia](https://en.wikipedia.org/wiki/Standard_illuminant)) within 0.003 (unit test).

## What is *not* physical (say so when showing it)

- Explosion: **no blast wave** (no compressible shock), art-directed constants (burn, cooling, confinement, noise), semi-Lagrangian
  advection smears detail; far below Houdini's resolution and renderer. An earlier compressible Euler solver (replaced) kept mass and energy
  to 1e-14 and grew a strong blast front as t^0.37 against Sedov–Taylor's 0.4, but showed spheres; it is in git history (`95bab3a`).
- Explosion's box: smoke leaves through the open sides and top. The picture's frame ends below the box's top, and the drawn gas (not
  the solved one) thins out over the last 14 cells before the sides and top, so no flat face of the box is seen. The logo is rigid and
  fixed: the gas's push on it is not turned into motion, and it is not heated.
- Rocks: spheres to the collisions, whatever their drawn shape; no spin or friction between rocks; the gas does not flow round them.
- Water: wall forces and undoing a move through a wall instead of boundary particles; a speed clamp; gravity chosen for how it flows on
  screen, no surface tension; the white spray is drawn from the particles' speed, not simulated. The logo's motion costs almost no
  computing; the particle count does.

## Checks (unit tests, `tests/Mazesta.Diagnostics.Tests/{Pyro,Water}Tests.cs`)

- Same bits on 1 thread and all threads.
- Explosion: soot forms, the heat's centre rises, the pressure solve leaves 1–3 % of the divergence on the test grid; values stay finite and non-negative.
  A body hung over the charge is reached by the smoke on its underside and holds no gas inside. The app's own scene was stepped to 620
  steps (two and a half rounds, in a harness, before the rocks) and stayed sane.
- Rocks (`1cf5583`): in 150 steps they collide with the floor, a body and one another and are never under the floor or centred in the body.
- Water: no particle leaves the vessel, density stays within 5 % in the test vessel, the level rises; a swaying vessel moves its water
  from side to side. The app's own scene was stepped to 15,000 steps (three rounds, in a harness) on the smaller logo of `3dee942`, and
  through one round (5000 steps) on the present one, and stayed sane.
- On `05374d1` the Diagnostics (404), Desktop (144), Core (664) and GPU (108) non-hardware tests pass; the other test projects were not
  run again. In some full-solution runs of earlier builds the time-limited `CpuStressTests.Linpack_fills_memory_and_says_how_much`, and
  once `MemoryTests.A_real_short_run_over_128_mib...`, failed; both pass when `Mazesta.Diagnostics.Tests` runs alone. Not investigated.

## The benchmarks' length (`c57d4a1`)

A run is a fixed work, not a time: one round from the same start (240 steps of the explosion, 5000 of the water; three or five rounds can
be chosen), timed whole from step 2; the picture, drawn between blocks of steps, is not timed. A run still short of its work after
twelve times its listed length (3 minutes a round for the explosion, 5 for the water) is given up with no number. Before, a run lasted three minutes and its speed was the median block's, so a faster processor
sampled other stages of the explosion than a slower one. Workload versions: explosion 4, water 4 (earlier records and lists start over).

## Measured in the published app (`05374d1`, 3950X, all 32 threads - the default -, one round)

| Benchmark | Result | Time solving | Package power, avg | Temperature, avg / max | App's share of the whole CPU, avg |
|---|---|---|---|---|---|
| Explosion (v4, 7.0 M cells, 240 steps) | 12.83 MCUPS | 130 s | 110 W | 73 / 75 °C | 89.6 % |
| Water (v4, 5000 steps, 68 % full at the end: 845,592 particles) | 1.26 Gpairs/s | 221 s | 128 W | 77 / 78 °C | 87.7 % |

With the picture, a run took about 2.7 and 4.3 minutes. **Run-to-run spread is large:** the explosion's code did not change since
`3dee942`, whose run gave 10.83 MCUPS in 155 s with an 83.5 % share. Compare machines on several runs with other programs closed. The
water's smaller logo of `3dee942` gave 1.07 Gpairs/s in 209 s with a 78.2 % share (version 3, not comparable); how much of the share's rise
is the parallel drawing and how much is spread was not separated (in a harness with the app's drawing pace the new water used about 82 %).

On a slower machine a run is longer by the ratio of speeds (on a 6-core desktop perhaps 7-12 minutes a round). That, and how long the
9985WX takes (expected well under the 3950X), are estimates, not measured. On it, run three rounds on both machines: one may be too short
for the clocks to settle.

The two tests (60 s each, `--selftest=tests60:cpu.blast,cpu.water`) passed with 0 errors, each with one repeat compared bit for bit: the
explosion after 45 steps (before the gas reaches the logo), 101 W and 70.7 °C on average (72.1 °C max), the app using 85 % of the
processor; the water after 616 steps, 128 W, 76.6 °C (77.9 °C max), 87 %. The tests' default length (300 s) was not run in the app.

The benchmarks page (`05374d1`) lists the two CFD rows, each with 1, 3 and 5 rounds (3 and 5 were not run). Run opened the window, Cancel
closed it in 1.5 s and the row showed "cancelled". While the explosion runs the page is
**slow to answer**: a UI Automation search of the page took 10-12 s against 0.24 s idle (0.7 s and a 0.23 s Cancel on `af3c480`, which left
the processor less busy). That search is thousands of calls between processes; a single click acted in about a second. Closing the
simulation window also cancels.

## Why not 100 % of the processor

**Task Manager does show 100 %.** Windows' counters, sampled every 5 s on `05374d1` while the benchmarks page's explosion and the two 60 s
tests ran: `% Processor Time` of the whole machine 97-99 % during the explosion and 91-95 % during the water; `% Processor Utility` (the
figure Task Manager shows, cut off at 100) 114-115 and 100-104; 5-20 % between runs. The lower figure in a result (84-90 %) is the app's
own processor time over the run's wall time, without other programs. Earlier builds were not sampled this way.

The app's own figure is below 100 %. Measured on the 3950X in a harness (the solvers alone, no picture; temporary counters at the threads' meeting point; runs vary about
10 %):

- With 32 threads the processor was 78-89 % busy and threads spent 20-30 % of their time waiting for one another at the ends of passes.
- Rocks: no difference (80.3 % busy without, 80.4 % with; about 3 % more time).
- One thread a core (16): almost no waiting (1-2 %), about 49 % of logical processors busy, and the **same or higher speed** (explosion
  12.5 and 11.5 against 10.9 and 11.0 MCUPS; water 1.45 and 1.25 against 1.22 and 1.12 Gpairs/s). A higher percentage is not more speed.
  The default stays all logical processors; "one a physical core" can be chosen.
- Waiting threads that never sleep (a spin of 400,000 turns in place of 4,000): 94-97 % busy, speed within the spread (explosion 11.57
  against 11.55 MCUPS, water 1.15 against 1.22 Gpairs/s, two runs each). The added load is waiting, not computing, so it was **not**
  adopted; it is the owner's choice.
- Smaller pieces of work (256 a share in place of 32): a few points busier, speed difference inside the spread; not adopted.
- Done: the water picture's one-thread part now runs on every thread (`2061778`); a frame takes 28-30 ms in the harness.

## Threads

Default: a thread pinned on every logical processor, in every processor group; "one a physical core" can be chosen (a separate record).
How this was reached, on the 3950X: with threads that yielded while waiting, 32 against 16 gave the explosion 4 against 12 steps/s and
water 0.12 against 1.3 Gpairs/s - any program on one logical processor stalled the whole crew. The threads now sleep while waiting, and in
the explosion and water a thread done with its share takes over what a slower one has not reached. After that, in the app, 32 threads were
within 3 % (explosion) and 9 % (water) of 16 over a test cycle, and the full benchmark runs above are faster than the earlier 16-thread
ones. In a bare harness (no app) 32 threads were still 20-35 % behind 16. (Those figures are of `e32f805` and before.)

Priority: the threads run at normal priority. One step lower was tried for the page's slowness: the search fell to 5-9 s and Cancel to
0.5 s, but two runs gave 12.80 and 11.23 MCUPS (explosion) and 1.38 and 1.40 Gpairs/s (water), in the second with the app's share of the
processor down to 81-84 %; it was not kept. (Figures of `cec26d6` and before; the later comparison is under "Why not 100 %".)

## Size

Published `Mazesta-Admin` without `Data`: 249,266,115 bytes (the first wind tunnel only) → 249,348,148 (all four simulations) →
249,209,590 (`9f1ea59`) → 249,343,716 (`cec26d6`, +0.13 MB: the two benchmarks removed, the explosion under the logo and the sharing
fix together; not measured a commit at a time) → 249,302,098 (`3ff192a`, −0.04 MB: the two tests and their solver removed) → 249,318,512 (`3dee942`, +0.02 MB: the fixed work, the rocks and the
water together; not measured a commit at a time) → 249,319,572 (`05374d1`, +0.001 MB: the parallel drawing, the colour and the bigger
logo). No new packages or assets.

## To compare with the 9985WX

1. Fill **all 8 memory channels** (the site's list shows that system with 4×32 GB): the explosion's large grid leans on memory bandwidth.
2. Run both CFD benchmarks on both machines with the same settings, close other programs. Unattended:
   `Mazesta-Admin.exe --selftest=bench:bench.cpu.blast,bench.cpu.water`; send back the `selftest-bench-*.txt` file from `Data/logs`.
   The tests: `--selftest=tests60:cpu.blast,cpu.water`.
3. Expectation, not measured: the water follows cores × clock; the explosion (about 1.1 GB) leans on memory bandwidth as well.
