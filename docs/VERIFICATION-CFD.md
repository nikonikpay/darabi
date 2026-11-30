# Verification: the CPU fluid simulations (CFD)

Done on 2026-11-30 on one machine: AMD Ryzen 9 3950X (16 cores, 32 threads), 64 GB DDR4-2133 in two channels, Windows 11,
published builds of `9f1ea59` to `cec26d6` (each figure below says which). **Not run on a Threadripper PRO 9985WX, on any AVX-512 processor, or on a machine with more than 64 logical
processors.** The AVX-512 paths are covered only by the run-time check (a small case on the chosen threads and width must give the same
bits as the one-thread scalar reference, else the run is Failed).

## What is simulated, and from where

| Row | Method | Sources / standard practice |
|---|---|---|
| `cpu.cfd` wind past the logo (a test only; its benchmark was removed on 2026-11-30) | Lattice Boltzmann D3Q19, BGK, single precision, two lattices, pull scheme; inlet cells reset to the wind's equilibrium (keeps their density) | the standard lattice Boltzmann method |
| `cpu.air` PC case (a test only; its benchmark was removed on 2026-11-30) | The same with the Smagorinsky eddy model; fans hold the velocity of their cells; still air on the box's outer cells | standard LBM-LES |
| `bench.cpu.blast`, `cpu.blast` explosion | Incompressible gas on a staggered grid of 192×240×152 (7.0 M cells, about 1.1 GB); the logo hangs over the charge as a solid body (no flow through its faces, its underside about 100 cells up, about 140 wide, 38 high, 32 deep; it does not move); combustion fuel → heat, soot, gas (divergence source); buoyancy, radiative cooling, vorticity confinement, two scales of noise; MacCormack advection of fuel, heat, soot and dust (velocity forward only: corrected too, the flow blew up, speeds past 40 cells a step within 220 steps); 60 Jacobi iterations; a charge, two smaller ones 9 and 22 steps after it, burning debris trails and ground dust; a new round every 240 steps; drawn at 1280×720 with the logo's mesh | [Houdini pyro](https://www.sidefx.com/docs/houdini/pyro/background.html) (same fields and step order); Feldman, O'Brien, Arikan, [Animating Suspended Particle Explosions, 2003](https://escholarship.org/uc/item/4jk7m50m); Fedkiw, Stam, Jensen 2001 (confinement) |
| `bench.cpu.water`, `cpu.water` water in the logo | Weakly compressible SPH, Wendland kernel, Tait equation of state, artificial viscosity; stable counting sort; one inlet per separate part of the logo | standard WCSPH; particle colour = speed, as in [S. Lague's Fluid-Sim](https://github.com/SebLague/Fluid-Sim) (its 3D particle shader maps speed to a gradient) |

The fire's colour is Planck's law through the CIE 1931 matching functions; at 2856 K it gives illuminant A's chromaticity
(x 0.4476, y 0.4075; [Wikipedia](https://en.wikipedia.org/wiki/Standard_illuminant)) within 0.003 (unit test).

## What is *not* physical (say so when showing it)

- Explosion: **no blast wave** (no compressible shock), art-directed constants (burn, cooling, confinement, noise), semi-Lagrangian
  advection smears detail; far below Houdini's resolution and renderer. An earlier compressible Euler solver (replaced) kept mass and energy
  to 1e-14 and grew a strong blast front as t^0.37 against Sedov–Taylor's 0.4, but showed spheres; it is in git history (`95bab3a`).
- Explosion's box: smoke leaves through the open sides and top. The picture's frame ends below the box's top, and the drawn gas (not
  the solved one) thins out over the last 14 cells before the sides and top, so no flat face of the box is seen. The logo is rigid and
  fixed: the gas's push on it is not turned into motion, and it is not heated.
- Water: wall forces and undoing a move through a wall instead of boundary particles; a speed clamp; inlets stop near full.
- PC case: simplified geometry, no heat. Wind tunnel: periodic box.
- Tracers move four times faster than simulated time (the same factor on every machine); their tails follow the field as it is now.

## Checks (unit tests, `tests/Mazesta.Diagnostics.Tests/{Cfd,Pyro,Water}Tests.cs`)

- Same bits on 1 thread and all threads; for the lattice also scalar = AVX2.
- Lattice: a shear wave decays as exp(−νk²t) within 0.1 % (0.72449 measured, 0.72522 theory); mass drift 1.5e-10 per cell per step.
- Case: air moves inward beyond every intake fan (0.07 cells/step) and outward at every exhaust (0.11–0.12); mass kept.
- Explosion: soot forms, the heat's centre rises, the pressure solve leaves 1–3 % of the divergence on the test grid; values stay finite and non-negative.
  A body hung over the charge is reached by the smoke on its underside and holds no gas inside. The app's own scene was stepped to 620
  steps (two and a half rounds, in a harness) and stayed sane.
- Water: no particle leaves the vessel, density stays within 5 % in the test vessel, the level rises.
- All non-hardware tests pass (the full solution, on the explosion's commit `09ba8fa`). In some other full-solution runs the time-limited
  `CpuStressTests.Linpack_fills_memory_and_says_how_much`, and once `MemoryTests.A_real_short_run_over_128_mib...`, failed; both pass when
  `Mazesta.Diagnostics.Tests` runs alone. Not investigated.

## Measured in the published app (3950X, all 32 threads - the default -, 180 s each)

| Benchmark | Build | Result | Package power, avg | Temperature, max | App's share of the whole CPU, avg |
|---|---|---|---|---|---|
| Explosion (workload v3, 7.0 M cells) | `09ba8fa` | 13.43 MCUPS, 292 steps (1.22 rounds) | 109 W | 76 °C | 90.8 % |
| Water (workload v2) | `9f1ea59` | 1.52 Gpairs/s, 10,885 steps, 91.8 % full | 133 W | 79 °C | 92.3 % |

The explosion's earlier workload (v2, 5.1 M cells, `9f1ea59`) gave 21.26 MCUPS and 2.5 rounds: not comparable. A cell now costs more
as well as there being more of them; in a harness the taller grid alone cost 17 % a cell, and the rest of the difference is not explained.
Not 100 %: threads wait for each other at the end of every pass.

Tests `cpu.cfd`, `cpu.air`, `cpu.blast`, `cpu.water`, 60 s each in the app (`09ba8fa`): all **Passed**, 0 errors; 3 repeats compared bit
for bit for the tunnel (after 100 steps) and the case (285), 1 for the explosion (47 steps: it ends before the gas reaches the logo) and
the water (2462). A default-length (300-360 s) test was not run in the app.

The benchmarks page (`cec26d6`) lists two CFD rows, the explosion and the water. Run opened the window, Cancel closed it in 1.1-1.3 s and
the row showed "cancelled". While the explosion runs the page is **slow to answer**: a UI Automation search of the page took 10-14 s
against 0.25 s idle (0.7 s and a 0.23 s Cancel on `af3c480`, which left the processor less busy). That search is thousands of calls
between processes; a single click acted in about a second. Closing the simulation window also cancels.

Run-to-run spread on a desktop with other programs is large for some figures: earlier builds' runs gave 15.5-25 MCUPS (the 2.5 M cell
explosion), 0.73-0.98 Gpairs/s (water, one thread a core) and 389-949 MLUPS (the 12 MB tunnel). Close other programs and run twice.

## Threads

Default: a thread pinned on every logical processor, in every processor group; "one a physical core" can be chosen (a separate record).
How this was reached, on the 3950X: with threads that yielded while waiting, 32 against 16 gave the explosion 4 against 12 steps/s and
water 0.12 against 1.3 Gpairs/s - any program on one logical processor stalled the whole crew. The threads now sleep while waiting, and in
the explosion and water a thread done with its share takes over what a slower one has not reached. After that, in the app, 32 threads were
within 3 % (explosion) and 9 % (water) of 16 over a test cycle, and the full benchmark runs above are faster than the earlier 16-thread
ones. In a bare harness (no app) 32 threads were still 20-35 % behind 16. (Those figures are of `e32f805` and before.)

Priority: the threads run at normal priority. One step lower was tried for the page's slowness: the search fell to 5-9 s and Cancel to
0.5 s, but two runs gave 12.80 and 11.23 MCUPS (explosion) and 1.38 and 1.40 Gpairs/s (water), in the second with the app's share of the
processor down to 81-84 %; it was not kept.

## Size

Published `Mazesta-Admin` without `Data`: 249,266,115 bytes (the first wind tunnel only) → 249,348,148 (all four simulations) →
249,209,590 (`9f1ea59`) → 249,343,716 (`cec26d6`, +0.13 MB: the two benchmarks removed, the explosion under the logo and the sharing
fix together; not measured a commit at a time). No new packages or assets.

## To compare with the 9985WX

1. Fill **all 8 memory channels** (the site's list shows that system with 4×32 GB): the explosion's large grid leans on memory bandwidth.
2. Run both CFD benchmarks on both machines with the same settings, close other programs. Unattended:
   `Mazesta-Admin.exe --selftest=bench:bench.cpu.blast,bench.cpu.water`; send back the `selftest-bench-*.txt` file from `Data/logs`.
   The tests: `--selftest=tests60:cpu.cfd,cpu.air,cpu.blast,cpu.water`.
3. Expectation, not measured: the water follows cores × clock; the explosion (about 1.1 GB) leans on memory bandwidth as well. The
   wind-tunnel benchmark, which ranked memory bandwidth and showed the large caches size by size, was removed at the owner's wish
   (it is in git history, `9f1ea59`).
