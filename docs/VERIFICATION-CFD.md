# Verification: the CPU fluid simulations (CFD)

Done on 2026-11-30 on one machine: AMD Ryzen 9 3950X (16 cores, 32 threads), 64 GB DDR4-2133 in two channels, Windows 11,
published builds of `9f1ea59` to `2a362f6` (each figure below says which); the water's version 6 (`88a452c`) on 2026-12-01 on the same
machine; the explosion's version 7 (`596b887`) the same day. **Explosion version 7 and water version 6 have not been run on a Threadripper PRO 9985WX, on any AVX-512 processor, or on a machine
with more than 64 logical processors** (the owner ran version 4 on a 9985WX). Every run checks itself: a small case on the chosen threads must give the same bits as on one thread, else it is Failed.

The wind-tunnel and PC-case simulations (lattice Boltzmann), their benchmarks (`7ba7ec5`) and tests (`3ff192a`), were removed on
2026-11-30 at the owner's wish; the code and its results are in git history up to `2260149`.

## What is simulated, and from where

| Row | Method | Sources / standard practice |
|---|---|---|
| `bench.cpu.blast`, `cpu.blast` explosion (v7) | Incompressible gas on a staggered grid of 256×240×176 (10.8 M cells, about 1.8 GB); the logo hangs over the charge as a solid body (no flow through its faces, its underside 122 cells up, about 130 wide, 35 high, 30 deep; it does not move); combustion fuel → heat, soot, gas (divergence source); buoyancy of heat against the weight of soot and dust, radiative cooling, vorticity confinement, four octaves of noise in hot cells; soot and dust are carried and never faded; semi-Lagrangian advection along paths traced by third-order Runge-Kutta, with the MacCormack correction for fuel, heat, soot and dust (velocity forward only: corrected too, the flow blew up); 60 Jacobi iterations; one charge a round (17 constant-grid cells in radius), burning debris; ground dust: nothing is laid beforehand, it is taken from a store on the floor by the wind over it above a threshold and by the blast front, whose radius follows Sedov–Taylor (time to the power 2/5), which also sets the gas on the ground behind it to 5/6 of the front's speed; 40 rocks a charge, thrown from the middle of the hot gas 28 to 48 steps after it: rigid spheres, 2-5 cells in radius, drawn as rough stones, under gravity, bouncing off the floor, the logo's cells and one another (6 substeps, momentum shared by mass); the gas in and out to 1.8 radii of each is drawn towards its speed before the pressure solve (direct forcing), the gas also carries the rocks a little, and a burning one leaves heat and soot; a new round every 240 steps; drawn at 1920×1080 | [Houdini pyro](https://www.sidefx.com/docs/houdini/pyro/background.html) (same fields and step order); Feldman, O'Brien, Arikan, [Animating Suspended Particle Explosions, 2003](https://escholarship.org/uc/item/4jk7m50m); Fedkiw, Stam, Jensen 2001 (confinement) |
| `bench.cpu.water`, `cpu.water` water in the rocking logo (v6, `88a452c`) | Weakly compressible SPH, Wendland kernel, Tait equation of state, artificial viscosity; stable counting sort; logo about 485 particle spacings wide and 34 deep (1,241,578 particles if every part were full), 5 parts, 45 % full at the start; the 3 large parts are each fed by a sheet of water about 20 spacings thick leaving the part's upper left corner level (one layer each time the last has moved a spacing, never onto a standing particle) up to 85 %, the 2 dots have no inlet; the logo rocks 10 degrees each way once every 5000 steps, the right end rising first, and the water feels gravity (0.15) turned the other way; drawn as one surface (picture only) | standard WCSPH; screen-space fluid rendering |

The fire's colour is Planck's law through the CIE 1931 matching functions; at 2856 K it gives illuminant A's chromaticity
(x 0.4476, y 0.4075; [Wikipedia](https://en.wikipedia.org/wiki/Standard_illuminant)) within 0.003 (unit test).

## What is *not* physical (say so when showing it)

- Explosion: **the blast wave is not solved** (no compressible shock). Set by hand, not computed: the front's size (2.2 charge radii at
  step 20) and its uneven outline (noise), where it stops mattering (0.42 of the box's depth), the ground velocity given to the gas behind
  it, how much dust the front and the wind take up and the dust's weight; the constants of burning, cooling, buoyancy and confinement; the
  noise in the hot gas; the 140 burning debris points; the rocks' pull on the gas. Semi-Lagrangian
  advection smears detail; far below Houdini's resolution and renderer. An earlier compressible Euler solver (replaced) kept mass and energy
  to 1e-14 and grew a strong blast front as t^0.37 against Sedov–Taylor's 0.4, but showed spheres; it is in git history (`95bab3a`).
- The picture only: dust in the smoke's shadow is drawn partly lit (a fixed colour set by hand, standing for the light the dust and
  smoke round it scatter, which is not computed). Without it the shaded middle of the dust ring had the ground's colour and looked
  bare, though dust is there: the solved gas holds a thin layer in the middle (about a tenth of the rim's density a cell near the
  ground at step 90), where the wind after the front is too weak to lift more.
- Explosion's box: smoke leaves through the open sides and top. The whole box is in view; the drawn gas (not the solved one) thins out
  over the last 14 cells under the top and along a rounded, uneven rim inside the sides, so no flat face is seen. The solved plume fills
  the box's width late in a round. The logo is rigid and fixed: the gas's push on it is not turned into motion, and it is not heated.
- Rocks: spheres to the collisions, whatever their drawn shape; no spin or friction between rocks; they are not solid cells in the
  pressure solve - the gas round them is drawn to their speed (a forcing, not a boundary), and their drag on the gas is not taken back
  from their own momentum.
- Water: wall forces and undoing a move through a wall instead of boundary particles; a speed clamp; gravity chosen for how it flows on
  screen, no surface tension; the white spray is drawn from the particles' speed, not simulated. The logo's motion costs almost no
  computing; the particle count does.
- Water, the rocking: only the turned gravity acts. The accelerations of the rocking itself (the turn quickening, centrifugal, Coriolis)
  are **left out**: tried in the trial of 2026-12-01, at this pace they beat the weak gravity at the logo's ends, water stood as a column
  under the raised left end's ceiling, and along the bottom strokes they cancelled the tilt's sideways pull. The inlets' ripples are a
  formula, not turbulence. At 10 degrees the sideways pull (0.15 × sin 10° ≈ 0.026) is about that of version 5's sliding (≈ 0.028).

## Checks (unit tests, `tests/Mazesta.Diagnostics.Tests/{Pyro,Water}Tests.cs`)

- Same bits on 1 thread and all threads.
- Explosion: soot forms, the heat's centre rises, the front takes up a ring of dust (none lies there beforehand) that spreads and stays mostly low on the test grid, the pressure solve leaves under 4 % of the divergence on the test grid; values stay finite and non-negative.
  A body hung over the charge is reached by the smoke on its underside and holds no gas inside.
- Rocks: in 150 steps they collide with the floor, a body and one another and are never under the floor or centred in the body; none is
  there before its delay, and afterwards the gas where a flying rock is goes its way (in the test, all 8 measured rocks: 0.25 to 0.63 of the rock's speed along its way, against 0.00 to 0.05 in the same explosion without rocks).
- Water: no particle leaves the vessel, density stays within the test's limit in the test vessel, the level rises; a rocking vessel's water
  runs to its low side; a part without an inlet keeps the water it started with. Version 6's scene gave the same bits as the owner-approved
  trial's own solver at steps 0, 1, 40, 400, 1250, 2500 and 3750 (a harness outside the repository). The explosion was stepped through one
  round (240 steps).
- With explosion version 6, `MemorySequenceTests.A_short_run_of_a_preset...`, `MemoryTests.A_real_short_run_over_128_mib...` and
  `CpuStressTests.Linpack_fills_memory...` failed once in the whole-solution run and passed when `Mazesta.Diagnostics.Tests` ran alone
  (406); every other non-hardware test passed.
- On `596b887` (explosion version 7, water version 6) all non-hardware tests of the solution pass, run a project at a time (1,802).
- On `2a362f6` all non-hardware tests of the solution pass; `MemoryTests.A_real_short_run_over_128_mib...` failed once in the whole-solution
  run (it is timed; the machine was loaded) and passed when `Mazesta.Diagnostics.Tests` ran alone (405).
- On `88a452c` `CpuStressTests.Linpack_fills_memory_and_says_how_much` failed once in the whole-solution run and passed when
  `Mazesta.Diagnostics.Tests` ran alone (406); every other non-hardware test passed.

## Against answers known on paper (`CfdMeasure.exe accuracy still|slosh|water|blast|blast-light`, 2026-12-24)

Nothing in it is timed, so a busy computer does not change it. The solvers are the benchmarks' own, unchanged.

| Check | Result |
|---|---|
| Water at rest: density at each height against Tait's law under the weight above | on average +0.1 %; single layers of 5 cells ±1 to ±9 %, up and down by turns (particles settle in layers) |
| A box of water rocked and let go: its natural frequency against linear wave theory | 0.0713 against 0.0735 a time unit, −3.0 % |
| Explosion, light grid: divergence the 60 pressure sweeps leave | 3.9 % at step 15, 1.2 % at 105, 0.5 % at 240 |
| Explosion, heavy grid: the same | at most 5.6 % (step 45), 1.6 % at 135, 0.7 % at 240 |
| Any density below zero in the explosion | none |
| Water, the benchmark's scene, over its 7500 steps: density over that at rest | median 1.003 to 1.012, 99 % of particles under 1.05, the highest 1.21 at the splash |
| The same: fastest particle; particles held at the speed limit | 7.5 (step 1500), later about 6; 99.9 % of particles under 5.5; none at the limit |

What this says: the equations are solved as they are written, at the grade of film and game effects. It is not an engineering code: an engineering
solver drives the divergence left over far lower, keeps the sound speed at ten times the fastest flow (here 16 against 7.5 at the
fastest particle, about twice), and is validated against experiments, which these are not.

## The professional size (`0d8a32cc`, `7e68b0fd`, 2026-12-24): the default from now on

The options are now professional, heavy and light. Heavy and light keep their code, their bits (the tests' hashes are unchanged), records
and lists; professional has its own (`size=pro`), so nothing starts over.

| | Explosion | Water |
|---|---|---|
| Work of a round | 320×224×224 = 16.06 million cells, 200 steps, 80 pressure sweeps a step | 1,222,382 particles, 5000 steps |
| Method | third-order Runge-Kutta paths, cubic interpolation over 64 cells held within its neighbours; pressure by over-relaxed (Chebyshev) sweeps in blocks of a core's own cache | the same weakly compressible SPH as before, in a tank with solid bodies standing in it |
| Scene | a charge behind the golden logo standing on the ground | a dam bursting over the golden logo |

Checks (`CfdMeasure.exe accuracy dam|blast-pro`; not timed):

- Dam break against Martin and Moyce's measured one (1952, a column twice as high as wide): the front's time at 1.89 to 7.0 widths off by +2.2 to −4.4 %,
  1.9 % on average; its fastest speed 1.75 against 1.71 measured. The height at the back wall is worse: 11.1 % on average, from −11 to
  +18.8 % (the last two points late).
- Explosion: divergence left after the solve 2.1 % at step 1, 0.84 % at 10, 0.48 % at 20, 0.39 % at 30.
- Same bits on one and on all threads; a full water round lost no particle, density at most 1.17 of that at rest. The fastest water particles
  touch the speed limit of 8 around steps 1900 to 2900 (a few of them): there the limit, not the equations, sets their speed.

Speed against more cores (3950X, DDR4-2133, one thread a core, one quiet run each, 7 to 10 % other load):

| | 4 cores | 16 cores | gain | the older sizes |
|---|---|---|---|---|
| Water | 0.42 Gpairs/s | 1.44 | **3.4 times** | 2.9 |
| Explosion | 4.37 MCUPS | 11.21 | **2.6 times** | 2.1 |

The aim was 2.9 for both: **the explosion misses it.** Its advection gains 3.6 times, its pressure solve 1.5: that part still waits for the
memory. Other block sizes (32 to 96 cells wide, 16 or 32 deep), 8 sweeps a block and another block order were each tried: none was faster
beyond the noise. Fewer sweeps cost the accuracy: 56 leave up to 3.2 % of the divergence and 40 up to 9.6 %, against 2.1 % (0.4 % later on)
with 80, so 80 stay. With all 32 threads this computer is no faster than with 16 in the explosion (9.98 against 10.32 MCUPS, one after the
other, about 30 % other load) and little in the water (1.55 against 1.44, quiet). A machine with more memory channels is held back less. Still not physical: what the list above says, and it has **not been run on
any other processor, nor on more than 32 threads.**

In the published app (`40455977`, 3950X, all 32 threads, one round each, with a browser using about a quarter of the processor just before):
explosion **9.51 MCUPS** (336 s solving; advection 36 %, pressure 53 %, rest 11 %; 2.8 GB on average), water **1.36 Gpairs/s** (312 s; density
and forces 89 %; 1.2 GB), check pictures equal before and after. Stress tests, 60 s each: both passed, 0 errors, one repeat compared.
Not run: a round on a quiet computer, three or five rounds, the English page.

Size: solvers +8,704 bytes (`0d8a32cc`), scenes, size and texts about +26 KB (`7e68b0fd`), before packing. No new packages or assets.

## The benchmarks' length (`c57d4a1`)

A run is a fixed work, not a time: one round from the same start (240 steps of the explosion, 7500 of the water; three or five rounds can
be chosen), timed whole from step 2; the picture, drawn between blocks of steps, is not timed. A run still short of its work after
twelve times its listed length (5.5 minutes a round for the explosion, 6 for the water) is given up with no number. Workload versions:
explosion 7, water 6 (earlier records and lists start over).

## Explosion version 7 in the published app (`596b887`, 3950X, all 32 threads, one round, 2026-12-01)

Version 7 hangs the logo lower (underside at cell 122, was 164) and draws shaded dust lit; the solver is version 6's.

`--selftest=bench:bench.cpu.blast`: **9.09 MCUPS**, 284 s solving, 240 steps on 256×240×176, the check case equal; package power
116 W on average, 75.1 °C on average (77.4 °C max), 92.1 % of the processor, about 2.1 GB of the app's RAM; solving time: advection
48 %, pressure 41 %, the rest 11 %; rock contacts in the round: 117 with the ground, 1 with the logo, 9 between rocks. The record's
workload version is 7. The window was captured about every 23 steps; steps 25, 73, 97, 120, 143, 188 and 231 were looked at: one
fireball; the cloud reaches the logo about step 73 and hides most of it from about step 143 (the smoke in front of it); dust is seen
in the ring's middle from step 73 on. Smoke reaches nearer the box's sides than in version 6 (in a harness, 8.6 % of the smoke in the
outer twentieth of x and z at step 239, against 4.9 %); no straight edge was seen in the frames looked at. The app's tray and lighting
server were open, as the app starts them. Versions 6 and 7 solve different work: their speeds are kept apart.

`--selftest=tests60:cpu.blast`: passed, 0 errors, one repeat compared bit for bit after only **20 steps** (before the first rocks are
out, which come at step 28; rocks are in the check case); 106.4 W on average (117.1 W max), 71.8 °C (73.6 °C max), 79 % of the processor.

Not run on version 7: other processors, how its speed grows with more cores, three or five rounds, the 300 s test, the English page,
the help page in the app, a screen smaller than 1920×1080.

## Water version 6 in the published app (`88a452c`, 3950X, all 32 threads, one round, 2026-12-01)

`--selftest=bench:bench.cpu.water`: **1.35 Gpairs/s**, 261 s solving, 7500 steps, 815,493 particles at the end (65.7 % of the capacity;
the same count as the trial's), the check case equal; package power 131 W on average, 76.3 °C on average (77.9 °C max), 90.6 % of the
processor; solving time: sorting 6 %, density and forces 91 %, the rest 3 %. With the picture the run took 5 minutes (the listed length
is still 6). The record was saved under `v=6`. The window was looked at once, at step 1164 (tilted 10 degrees, the sheets pouring, the
dots holding their water). The app's tray and lighting server were open, as the app starts them. Version 5 and version 6 solve different
work: their speeds do not compare.

`--selftest=tests60:cpu.water`: passed, 0 errors, one repeat compared bit for bit after 885 steps; 130.4 W on average (133.7 W max),
74.0 °C (76.6 °C max), 87 % of the processor.

Not run on version 6: other processors, how the speed grows with more cores (the figures under "Speed against more cores" are version
5's; the inlets add a short pass every 34 steps), three or five rounds, the 300 s test, the English page, the help page in the app.

## Measured in the published app (`2a362f6`, 3950X, all 32 threads - the default -, one round; explosion version 5, since replaced)

| Benchmark | Result | Time solving | Package power, avg | Temperature, avg / max | App's share of the whole CPU, avg | Solving time by part |
|---|---|---|---|---|---|---|
| Explosion (v5, 7.7 M cells, 240 steps) | 9.12 MCUPS | 202 s | 116 W | 73 / 76 °C | 90.5 % | advection 48 %, pressure 39 %, the rest 13 % |
| Water (v5, 7500 steps, 78 % full at the end: 971,036 particles) | 1.31 Gpairs/s | 307 s | 133 W | 78 / 80 °C | 86.2 % | sorting 7 %, density and forces 90 %, the rest 3 % |

With the picture, the two runs took about 4 and 5.5 minutes. The pictures were looked at during the runs (explosion at steps 55, 113 and
187; water at steps 179 to 5895). Run-to-run spread on this machine has been large (one unchanged explosion build gave 10.8 and 12.8
MCUPS), so compare machines on several runs with other programs closed. On a slower machine a run is longer by the ratio of speeds; that
is an estimate, not measured.

The two tests (60 s each, `--selftest=tests60:cpu.blast,cpu.water`) passed with 0 errors, each with one repeat compared bit for bit: the
explosion after 32 steps (only the first rocks are out by then; rocks are also in the check case), 110.9 W and 73.6 °C on average
(74.3 °C max), 85 % of the processor; the water after 829 steps, 130.9 W, 77.3 °C (78.1 °C max), 85 %. The tests' default length (300 s)
was not run in the app. The benchmarks page was last checked on `05374d1` (its code has not changed; the listed lengths have: 4 and 6
minutes a round).

## Speed against more cores

**The owner's report on version 4 (`402bdb0`):** a Threadripper PRO 9985WX against a Ryzen 9 9955HX3D (laptop) was 3.5 times faster in
the render benchmark, 1.94 times in the explosion and 2.3 times in the water. The site's list shows the 9985WX system with 128 GB
**(4×32 GB) at 4800 MT/s** (its memory benchmark of 2026-11-29): if that is the machine as measured, only 4 of its 8 memory channels are
filled (about 154 GB/s in theory, against about 90 for two channels of DDR5-5600; the laptop's memory speed is not known here). **Version 5
has not been run on either machine**, so what it does to those ratios is not known.

Measured on the 3950X in a harness (the solvers alone, no picture; the explosion's first 40 steps, the water's 200; 4 against 16 cores,
where a loop of arithmetic only gains 3.2 times):

- Before (`402bdb0`): explosion 7.50 → 11.84 MCUPS (1.6 times), its pressure solve no faster at all (12.1 → 13.6 s); water 0.466 → 1.352
  Gpairs/s (2.9 times), its particle sort slower with more threads (0.86, 0.82 and 1.20 s on 4, 8 and 16 cores); an empty pass over the
  threads cost 6, 10 and 29 µs on 8, 16 and 32 threads.
- Threads meeting in groups of sixteen, each clearing its own cursor (`ecaa559`): an empty pass 6, 9 and 23 µs (16 in a later run). The
  sort clears and sums only the cells its particles reach (`ebacb52`): measured on version 4's water setup, 0.472 → 1.395 Gpairs/s (3.0
  times), the sort 1.20 → 0.68 s on 16 cores. Neither was measured on more than 64 threads.
- Version 5 as committed, on 4 cores (two runs): explosion 3.89 and 3.93 MCUPS, water 0.473 and 0.468 Gpairs/s. On 16 cores with the app
  closed (three runs): explosion 7.88, 8.60 and 8.21 (median **2.1 times** the 4 cores), water 1.08, 1.41 and 1.34 (median **2.9 times**;
  from 2.3 to 3.0), its sort 0.40 to 1.26 s against about 0.63 s on 4. With the app, its tray and OpenRGB open, 16 cores gave less
  (explosion 7.31 and 7.59, water 1.00 and 1.11): the sort, where the threads meet most often, suffers most from other programs. In the
  app's full water round on 32 threads it took 7 % of the solving time. The arithmetic loop beside the runs is too short (0.1 s) to judge
  how quiet the machine was (it read 76 to 139 G mul-add/s on 16 cores).
- The explosion's advection (arithmetic) gains about 3.6 times from 4 to 16 cores; its pressure solve (memory) next to nothing.
- The pressure solve is deliberately plain Jacobi over the whole box, bound by memory bandwidth (the owner wants the memory to count). A
  version solving blocks several sweeps at a time gave the same bits and was about 50 % faster on the 3950X but leaned much less on the
  memory; it was taken out again and is not in git.

## Why not 100 % of the processor

**Task Manager does show 100 %** (sampled on `05374d1`: `% Processor Time` of the whole machine 97-99 % during the explosion and 91-95 %
during the water; `% Processor Utility`, the figure Task Manager shows, 114-115 and 100-104). The figure in a result (85-91 % on
`2a362f6`) is the app's own processor time over the run's wall time, without other programs. Measured on `05374d1` in a harness: waiting
threads that never sleep made the processor 94-97 % busy with no gain in speed (**not** adopted; the owner's choice), and one thread a core
was as fast or faster than two. A higher percentage is not more speed. The default stays all logical processors; "one a physical core" can
be chosen.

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
logo) → 249,322,273 (`2a362f6`, +0.003 MB: the four changes of version 5 and the 0.15.26 version commit; not measured a commit at a
time) → 249,186,591 (the build published 2026-11-30 23:36, with other work since `2a362f6`) → 249,187,601 (`88a452c`, water version 6,
+0.001 MB over that build) → 249,187,579 (the 0.15.27 build of 2026-12-01 10:08) → 249,188,894 (`bdb6c60`, explosion version 6,
+0.001 MB over it; without the Windows 11 menu's `ShellMenu` folder) → 249,188,990 (`596b887`, explosion version 7, +96 bytes for
its two commits together; same measure). No new packages or assets.

## To compare with the 9985WX

1. Fill **all 8 memory channels** first (the site's list shows that system with 4×32 GB): the explosion's pressure solve is bound by
   memory bandwidth.
2. Run both CFD benchmarks on both machines with the same settings, other programs closed, three rounds. Unattended (one round):
   `Mazesta-Admin.exe --selftest=bench:bench.cpu.blast,bench.cpu.water`; send back the `selftest-bench-*.txt` file from `Data/logs`.
   Each result's details now say what share of the solving time each part took, which shows where a machine is held back.
