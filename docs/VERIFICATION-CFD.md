# Verification: the CPU fluid simulations (CFD)

Done on 2026-11-30 on one machine: AMD Ryzen 9 3950X (16 cores, 32 threads), 64 GB DDR4-2133 in two channels, Windows 11,
published build of `af3c480`. **Not run on a Threadripper PRO 9985WX, on any AVX-512 processor, or on a machine with more than 64 logical
processors.** The AVX-512 paths are covered only by the run-time check (a small case on the chosen threads and width must give the same
bits as the one-thread scalar reference, else the run is Failed).

## What is simulated, and from where

| Row | Method | Sources / standard practice |
|---|---|---|
| `bench.cpu.cfd`, `cpu.cfd` wind past the logo | Lattice Boltzmann D3Q19, BGK, single precision, two lattices, pull scheme; inlet cells reset to the wind's equilibrium (keeps their density) | the standard lattice Boltzmann method |
| `bench.cpu.air`, `cpu.air` PC case | The same with the Smagorinsky eddy model; fans hold the velocity of their cells; still air on the box's outer cells | standard LBM-LES |
| `bench.cpu.blast`, `cpu.blast` explosion | Incompressible gas on a staggered grid; combustion fuel → heat, soot, gas (divergence source); buoyancy, radiative cooling, vorticity confinement, noise; MacCormack advection; 40 Jacobi iterations; debris trails and ground dust | [Houdini pyro](https://www.sidefx.com/docs/houdini/pyro/background.html) (same fields and step order); Feldman, O'Brien, Arikan, [Animating Suspended Particle Explosions, 2003](https://escholarship.org/uc/item/4jk7m50m); Fedkiw, Stam, Jensen 2001 (confinement) |
| `bench.cpu.water`, `cpu.water` water in the logo | Weakly compressible SPH, Wendland kernel, Tait equation of state, artificial viscosity; stable counting sort; one inlet per separate part of the logo | standard WCSPH; particle colour = speed, as in [S. Lague's Fluid-Sim](https://github.com/SebLague/Fluid-Sim) (its 3D particle shader maps speed to a gradient) |

The fire's colour is Planck's law through the CIE 1931 matching functions; at 2856 K it gives illuminant A's chromaticity
(x 0.4476, y 0.4075; [Wikipedia](https://en.wikipedia.org/wiki/Standard_illuminant)) within 0.003 (unit test).

## What is *not* physical (say so when showing it)

- Explosion: **no blast wave** (no compressible shock), art-directed constants (burn, cooling, confinement, noise), semi-Lagrangian
  advection smears detail; far below Houdini's resolution and renderer. An earlier compressible Euler solver (replaced) kept mass and energy
  to 1e-14 and grew a strong blast front as t^0.37 against Sedov–Taylor's 0.4, but showed spheres; it is in git history (`95bab3a`).
- Water: wall forces and undoing a move through a wall instead of boundary particles; a speed clamp; inlets stop near full.
- PC case: simplified geometry, no heat. Wind tunnel: periodic box.
- Tracers move four times faster than simulated time (the same factor on every machine); their tails follow the field as it is now.

## Checks (unit tests, `tests/Mazesta.Diagnostics.Tests/{Cfd,Pyro,Water}Tests.cs`)

- Same bits on 1 thread and all threads; for the lattice also scalar = AVX2.
- Lattice: a shear wave decays as exp(−νk²t) within 0.1 % (0.72449 measured, 0.72522 theory); mass drift 1.5e-10 per cell per step.
- Case: air moves inward beyond every intake fan (0.07 cells/step) and outward at every exhaust (0.11–0.12); mass kept.
- Explosion: soot forms, the heat's centre rises, the pressure solve leaves 1–3 % of the divergence on the test grid; values stay finite and non-negative.
- Water: no particle leaves the vessel, density stays within 5 % in the test vessel, the level rises.
- All non-hardware tests pass; `CpuStressTests.Linpack_fills_memory_and_says_how_much` (older, time-limited) can fail when every test
  project runs at once and passes when `Mazesta.Diagnostics.Tests` runs alone (408/408).

## Measured in the published app (3950X, one thread a core, 90 s each)

| Benchmark | Result |
|---|---|
| Wind tunnel, 12 / 40 / 90 / 230 / 560 MB / 2.2 / 8.8 GB (MLUPS) | 389 / 550 / 104 / 102 / 102 / **107** / 109 |
| PC case airflow | 93 MLUPS |
| Explosion | 20.4 MCUPS (17.5 on a second run) |
| Water | 0.98 Gpairs/s (0.86 on a second run), 64 % full |

The four benchmark runs above were made on `472bec7`; `af3c480` changes only how the logo is shaded in the explosion's picture.

Tests `cpu.cfd`, `cpu.air`, `cpu.blast`, `cpu.water`, 60 s each in the app (`af3c480`): all **Passed**, 3 repeats compared bit for bit, 0 errors.
Package power (max): 91 / 89 / 121 / 139 W; temperature (max) 63 / 60 / 73 / 79 °C. The wind tunnel and the case wait on this machine's
slow two-channel memory; the explosion and the water load the cores.
From the benchmarks page: Run opened the window, Cancel closed it in 0.23 s and the row showed "cancelled"; the page answered while the run
went on.

Run-to-run spread is up to about 15 % on a desktop with other programs; the small tunnel sizes vary more (12 MB: 389–720 in different builds).

## Threads

Default: one thread pinned on each physical core, in every processor group; "all threads" can be chosen (a separate record and list).
Measured on the 3950X with light background load, 32 pinned threads against 16: the explosion 4 against 12 steps/s, water 0.12 against
1.3 Gpairs/s - any program on one logical processor stalled the whole crew. The threads sleep rather than yield while waiting; in the
explosion and water, a thread done with its share takes over what a slower one has not reached (+29 % and +34 % in the app).

## Size

Published `Mazesta-Admin` without `Data`: 249,266,115 bytes (build with the first wind tunnel only) → 249,348,344 bytes with all four
simulations (+0.08 MB; no new packages or assets).

## To compare with the 9985WX

1. Fill **all 8 memory channels** (the site's list shows that system with 4×32 GB): large models are limited by memory bandwidth.
2. Run all four CFD benchmarks on both machines with the same settings, close other programs, and compare size by size.
3. Expectation, not measured: large wind-tunnel sizes follow memory bandwidth (about 1.6× the 9950X with 4 channels, more with 8);
   the 90–560 MB sizes may show more, where the larger cache holds the model; explosion and water follow cores × clock.
