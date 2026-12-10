# Embree as the reference for the CPU render

**Status: measured on one machine (Core Ultra 7 270K Plus). The benchmark itself is unchanged (still v3, still its own trees).**

## What was built
- `Render/Embree.cs`: Intel's Embree 4.5.0 (Apache-2.0, the kernels Corona and Cycles use) through its C interface, loaded by full path from `Redist\`
  (`embree4.dll`, `tbb12.dll`; fetched at build time, SHA-256 checked, see `Mazesta.Diagnostics.Gpu.csproj`). Not in the app's publish yet.
- `RenderScene(scene, embree: true)` sends the same scene through Embree: every mesh once (triangles in its own tree's order), every placed mesh an instance with
  its own matrix. `Sample`, shading, lamps, sky, seeds are the same code; only `Trace` differs. Where a ray must go on (cut-out leaf where its picture is clear,
  stained pane or water for a shadow ray, a lamp's own fitting) it starts again just beyond the hit.
- `tools/CpuRenderMeasure` now runs **both** engines on every configuration in turn (`own:` and `embree:` lines).
- Test `Embree_draws_the_same_garden_as_the_own_trees`: mean colour of a small picture within 3 % of the own engine's.

## Same work in both engines
Rays/sample 5.52747 (Embree) against 5.52748 (own); 101,882,260 against 101,882,516 rays: the paths are the same, so Mrays/s are comparable and the
samples/s ratio is the speed ratio.

## Core Ultra 7 270K Plus (24 threads, P 8 + E 16), 1 run, `docs/cpu-render-runs/cpu-render-270K-Plus-own-and-embree.txt`
| | own Mrays/s | Embree Mrays/s | Embree / own |
|---|---|---|---|
| all threads | 8.93 | 21.08 | 2.36 |
| P only (8) | 3.67 | 8.54 | 2.33 |
| E only (16) | 5.49 | 14.12 | 2.57 |
| 1 thread on a P core | 0.456 | 1.047 | 2.30 |
| 1 thread on an E core | 0.336 | 0.856 | 2.55 |

## Not known yet (the point of the next run)
How the **own** engine compares with Embree on an **AMD** processor. If the ratio there is also about 2.3, the own engine is merely slower everywhere and the
AMD-over-Intel gap is not its fault; if it is much lower on AMD, the own engine favours AMD and the difference is the correction to apply to carried results.
One run of the tool on an AMD machine answers it (no other number is needed): `CpuRenderMeasure.exe 3 20` on an idle machine, then send the
`cpu-render-<machine>.txt` beside the exe. Embree chooses its own instruction set (AVX2 / AVX-512 where the processor has it).

## Not verified
One run on one processor; not run in the app; no AMD machine; Embree's instruction set per processor is not logged; shadow rays use the nearest-hit query
(not `rtcOccluded1`) because their tint needs the panes in order, which a real renderer with an any-hit query would do faster on those rays.

## Ryzen 9 9950X (32 threads, AVX-512), 3 runs, `docs/cpu-render-runs/cpu-render-9950X-own-and-embree.txt`
| Mrays/s | 270K Plus | 9950X | 9950X / 270K |
|---|---|---|---|
| own, all threads | 8.93 | 14.88 | **1.67** |
| own, all threads, AVX-512 off in the JIT | (none on this CPU) | 10.66 | 1.19 |
| Embree, all threads | 21.08 | 26.94 | **1.28** |
| own, 1 thread | 0.456 (P) | 0.720 | 1.58 |
| own, 1 thread, AVX-512 off | | 0.514 | 1.13 |
| Embree, 1 thread | 1.047 (P) | 1.250 | 1.19 |

**What it shows.** The own engine is 2.36x slower than Embree on the 270K but only 1.81x on the 9950X, and the whole difference is the .NET JIT using AVX-512
encodings on the 9950X: switch AVX-512 off and the own engine drops 28 % on the 9950X (14.88 -> 10.66) while Embree does not change. With it off the
own engine's 9950X/270K ratio is 1.19 (one thread 1.13), near the 1.28 (1.19) Embree gives. So the AMD-over-Intel gap of the own engine is mostly a
code-generation effect of AVX-512 hardware (Zen 4/5; Intel desktop parts since Alder Lake have none), not a real difference in how fast the processors
trace rays. The own engine overrates a 9950X against a 270K by about 1.67 / 1.28 = 1.30.
Consequences for the old lists (not applied): processors with AVX-512 (Zen 4/5) are about 30 % high against those without (Intel 12th-15th gen, Zen 2/3);
Zen 2/3 vs Intel is a separate question that needs an Embree run on such a machine (the 3950X: 6.66 own).

## Against Corona 10's own benchmark (owner's screenshots, 2026-12-09/10)
Corona 10: 270K Plus 13,719,315 rays/s (machine DFM-PC, Windows 26300), 9950X 14,829,568 rays/s (DESKTOP-I6PMFVC): ratio **1.08**. Its rays/s are Corona's own count and not comparable
with ours in size, only in ratio. Ours, 9950X / 270K: own engine 1.67, own with AVX-512 off 1.19, Embree 1.28 (1.25 with Embree held to `isa=avx2`, 1.24 with `isa=avx512`:
Embree's instruction set does not matter here; `MAZESTA_EMBREE_CONFIG` passes such options to Embree). Embree is much nearer Corona than the own engine, yet still about 18 % kinder to the 9950X.
Open: whether that remainder is the scene (Corona's is far larger, memory-bound), SMT, or that the two Corona runs were on different Windows installs.
