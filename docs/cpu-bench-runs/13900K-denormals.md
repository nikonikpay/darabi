# The explosion benchmark is slowed by denormal numbers (found on the 13900K, 2026-12-12)

## Finding
The pyro solver produces very many denormal (subnormal) floats, mostly while the field is still nearly at rest. How much that costs depends on the
processor core, so `bench.cpu.blast` v7 ranks processors by how they handle denormals as much as by their speed.

16 steps from the start, MCUPS (`13900K-blast-threads.txt`):

| threads | as built | flush-to-zero | gain |
|---|---|---|---|
| 8 P cores | 7.83 | 12.49 | 1.6x |
| 16 E cores | 2.10 | 10.88 | 5.2x |
| all 32 | 9.22 | 18.67 | 2.0x |

One E core is 8x slower than one P core as built (0.131 against 1.03 MCUPS); in the render benchmark the same E core is only 1.8x slower.

Full run, 240 steps (the benchmark's own length):

| threads | as built | flush-to-zero | gain |
|---|---|---|---|
| 8 P cores, one thread each | 11.13 | 11.96 | 7 % |
| 8 P cores, both threads | 12.25 | 12.78 | 4 % |
| 24 cores, one each | 13.79 | 16.44 | 19 % |
| all 32 | 15.63 | 17.73 | 13 % |

The water benchmark does not change (1.23/0.67/2.04 against 1.26/0.63/1.97 Gpairs/s, short run).

## Proposed fix (NOT applied: it changes the workload, the owner decides)
Set flush-to-zero and denormals-are-zero in every solver thread, at the start of `PinnedCrew.Work`:

```csharp
[DllImport("ucrtbase.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int _controlfp_s(out uint current, uint value, uint mask);
...
_controlfp_s(out _, 0x01000000 /* _DN_FLUSH */, 0x03000000 /* _MCW_DN */);
```

Every x64 processor has this (no AVX-512 or other new instruction needed). It is what renderers and simulators normally do (Embree asks for it).
It needs a new workload version (7 -> 8), which starts a new comparison list for the explosion. `PinnedCrew` is shared with the water solver, so
water should either get a new version too or keep its threads as they are.

## Not verified
* The 9950X with flush-to-zero (run `CfdMeasure.exe 238 blast all` with the change there). Zen also pays for denormals, so its figure should rise too.
* That this is why the 270K Plus stands so high on the site's list: likely (its newer cores are said to handle denormals much faster), not measured.
* The thread default (all logical processors or one per core): on the 13900K "all" is faster than "one per core" (17.73 against 16.44 with FTZ), so
  leave it as it is unless the 9950X says otherwise.
* Why the app's own explosion run (17.49 MCUPS) is about 10 % above `CfdMeasure`'s full run of the same code (15.63, 15.94, 16.01): not explained.
  Elevation is not it (16.01 elevated). So compare figures only within one harness; the flush-to-zero gains above are all from `CfdMeasure`.

## Also seen: a preview window can push the render onto the E cores
In `CpuRenderMeasure` started from a background shell, the "all threads + preview" configuration left the P cores at 3-4 % load: own engine
3.30 against 7.74 Mrays/s without the window (`../cpu-render-runs/cpu-render-13900K-2026-12-12.txt`). This is very likely what spoiled the 12600K
session. The app's own run, started with its window shown, was not affected (own 8.00 Mrays/s, P cores at 5.4 GHz). Not tried: the app minimised.

## 9950X, 2026-12-13 (`9950X-ftz-2026-12-13.txt`)
Flush-to-zero hardly changes the 9950X. So applying it raises the Intel figure and not the AMD one: it widens the gap the owner complained about,
and the earlier guess that denormals explain the 270K's high place is not supported. The 270K itself is still not measured. The runs are noisy.
