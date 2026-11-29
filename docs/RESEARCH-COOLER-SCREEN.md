# Research: pictures and video on cooler screens

2026-11-29. Investigation only: the cooler got one standard USB descriptor read, no command of its own protocol, and nothing was written to it. Nothing here is implemented.

## The cooler on the test machine
Read on the machine:
- USB `3633:0009` "MYSTIQUE", device revision `0247`, driver `winusb.inf` (in Windows already).
- One vendor-specific interface (class `FF`), four bulk endpoints `0x01`/`0x81`/`0x02`/`0x82`, 64 bytes, full speed.
- Maker's program: DeepCool 1.2.2 (`C:\DeepCool\DeepCool.exe -autoRun`, plus "Deep Cool Helper Service", which ships HWiNFO). It bundles ffmpeg, ImageMagick and a firmware file `MYSTIQUE_2.70.bin`.

Not known: whether this unit is the 240 or the 360.

## The protocol, as published by others (not run by us)
- 48-byte command: `AA 2E`, command byte, payload, `HIDC`, 16-bit sum.
- Pictures and GIFs are **stored on the cooler** and keep showing after the program closes. Each frame is a baseline JPEG (JFIF header, standard Huffman tables), 480×640, behind a 64-byte `DCLd` header with frame count (one byte), frame index and delay.
- No video format is documented: a video would have to be cut into a short run of frames.
- Rotation and brightness: command `0x02`. Live sensor screen: the host has to keep sending it.
- Erase (`0x14`) deletes the stored content; reported as needed before another upload.
- Open points: which endpoint takes picture data differs between the 240 and 360 reports; upload was verified on a 240 (Linux), the Windows driver in these projects does sensors and rotation only; no one reports revision `0247`.
- One process at a time can hold the device, so the maker's program must be closed while another writes.

## Ways to do it in Mazesta
1. **Own driver over WinUSB** (recommended). Steps, each tried on the machine before the next: read status → brightness/rotation → one picture (erases what is on the screen: ask the owner first) → GIF → video as frames → live sensor screen from Mazesta's sensors. No firmware path is ever used.
2. **Open the maker's program** from Mazesta. No risk, no integration.
3. Driving the maker's window by UI automation: fragile, not recommended.

## Other brands
Each maker has its own protocol. liquidctl documents pictures/GIFs for NZXT Kraken (Z and 2023/2024 models; GIF not on 2023 firmware 2.x) and experimental uploads for MSI MPG Coreliquid. For Corsair, Lian Li, Thermalright and ID-COOLING the search found no confirmed open driver for their screens (it was not exhaustive).

## Sources
Reuse needs the licence notice in `THIRD-PARTY-NOTICES.md` (MIT, or MIT/Apache-2.0).
- <https://github.com/NguyenPhan2810/deepcool-mystique-aio> (protocol record in `re/findings/`)
- <https://github.com/dinoyoshi/serial-lcd-panel-client/blob/main/docs/PROTOCOL_DEEPCOOL_MYSTIQUE.md>
- <https://github.com/gpteixeira/mystique-control>
- <https://github.com/cassianorcarneiro/deepcool-display-controller/blob/main/PROTOCOL.md>
- <https://github.com/liquidctl/liquidctl/blob/main/docs/kraken-x3-z3-guide.md>
- <https://github.com/liquidctl/liquidctl/blob/main/docs/msi-mpg-coreliquid-guide.md>
