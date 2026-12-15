# Verification: overlay frame-generation figures (2026-12-16)

Machine: RTX 3090 (driver 32.0.16.2101), Ryzen 9 3950X. Game: Phantom Blade Zero, Reflex on.
Method: a 20 s ETW capture of each setting (elevated `logman`; DXGI, DxgKrnl, NVIDIA PCL and Intel-PresentMon providers),
decoded independently and replayed through `FrameRateMonitor`. The `.etl` files are not kept in the repository.

| Setting | Presented fps | Game fps (PCL PresentStart) | Multiplier | Input ping to present, median |
|---|---|---|---|---|
| DLSS frame generation off | 71 | 71 | 1.0 | 47 ms |
| DLSS frame generation on | 112 | 56 | 2.0 | 57 ms |
| FSR frame generation off | 71 | 71 | 1.0 | 46 ms |
| FSR frame generation on | 90 | 45 | 2.0 | 73 ms |
| XeSS frame generation off | 69 | 69 | 1.0 | 47 ms |
| XeSS frame generation on | 132 | 66 | 2.0 | 51 ms |

Averages over each capture. The captures are separate runs, not the same scene, so the columns do not rank the technologies.
The settings are the in-game option names as the owner chose them; the game's loaded modules could not be read, so which
library produced the frames was not checked (native DLSS frame generation is not offered on RTX 30 cards).

Found: PCL events are verbose (level 5); enabled at level 4, none arrived. No Intel-PresentMon frame-type events in the XeSS capture.

Not verified: the overlay on screen in this game, other games, a game without latency markers, multipliers above 2,
the lag figure against an external latency meter. Input ping to present leaves out mouse, keyboard and screen.
