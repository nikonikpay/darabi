# Research: pictures and video on cooler screens

2026-11-29. Investigation, a probe of status, rotation and brightness, then picture upload. In the app (Lighting page, "Cooler screen"): the screen test, and sending a picture, GIF or short video and removing it.

## The cooler on the test machine
Read on the machine:
- USB `3633:0009` "MYSTIQUE", device revision `0247`, driver `winusb.inf` (in Windows already).
- One vendor-specific interface (class `FF`), four bulk endpoints `0x01`/`0x81`/`0x02`/`0x82`, 64 bytes, full speed.
- Maker's program: DeepCool 1.2.2 (`C:\DeepCool\DeepCool.exe -autoRun`, plus "Deep Cool Helper Service", which ships HWiNFO). It bundles ffmpeg, ImageMagick and a firmware file `MYSTIQUE_2.70.bin`.

The owner says this unit is the 360, and that the 240 carries the same LCD (the 360 has one more fan; its fan lights already behave). Nothing in the app depends on the size. Not checked: that a 240 reports the same USB id (the app matches `3633:0009` only).

## Measured on this machine (2026-11-29, revision `0247`)
Only `0x10` (status) and `0x02` (settings) were sent, from a throwaway WinUSB program, with DeepCool closed. No other command.
- While DeepCool runs, opening the device fails with Win32 error 5: one program at a time.
- Both commands are answered (`55 2E`, byte 2 echoes `0x10`; `0x02` answers `55 2E 02 00`). No init sequence was sent first (DeepCool had initialised the cooler earlier in the boot).
- Status byte 4 reported rotation 0, 1, 2 and 3 as set. It changes about 0.1 s after `0x02`: a read right after the write still shows the old value. Status byte 5 was `FF`.
- A rotation stayed for 30 s after the handle was closed, with DeepCool still closed.
- After DeepCool was started again the rotation was back at its saved value (0): DeepCool re-applies its own settings, within a second or so of starting by its log.
- Brightness has no read-back; in a later run (100 and 10, three times) the owner saw it change.
- Payload sent: `01, gyro, rotation, 00, brightness`; rotation needs gyro `0`. DeepCool's saved values for this cooler: gyro on, rotation 0, brightness 30.

## The screen test in the app (same day, build `89cef6c`)
Decided by the owner: a test only, nothing lasting. Run in the published staff build on this machine:
- all four turns confirmed by the cooler's report; brightness sent (the owner had seen it change in the earlier probe);
- DeepCool closed for about 19 s and started again without administrator rights (token not elevated), with `-autoRun`;
- the window closed in the middle of a test: the test was cancelled, DeepCool was back within seconds and the app exited.
While DeepCool is closed the screen keeps showing its last picture, still (seen by the owner).
Not run: a machine without the cooler (the box is then hidden), a MYSTIQUE of another revision, a machine where DeepCool is not installed.
## Pictures sent from the app (same day)
The owner agreed to the erase before the first upload. Sent from the published staff build with the sequence of NguyenPhan2810/deepcool-mystique-aio (opening block, `0x14`, `0x0F`, header and JPEG in 64-byte pieces, `dcldfinish`, `0x08 01`, clock, status, info), all on the first pipe pair except status:
- one still picture (20 520 bytes, 1.7 s): the owner saw it, upright and uncut, at rotation 0;
- it was still there after DeepCool was started again (its screen style then the default). Not checked: after a reboot or power-off;
- **The header field at bytes 15-16 is the time of one whole round, not of a frame** (the published projects call it the per-frame delay). With each frame's own delay written there, eight frames at 500 ms ran in about a second and 60 frames at 1000 ms in under 4 s. The maker's program played the same 60-frame GIF correctly (its own metadata: `fps` 1, `duration` 60000). With the total written in every header, eight frames took about 4 s a round, as asked (seen by the owner). The field holds at most 65.5 s;
- 60 frames (705 651 bytes) took 5.6 s to send and played;
- the erase on its own ("Remove from the cooler") brought the readings back;
- after an upload the maker's program, on starting, can draw its own saved screen over the picture: seen once the owner had chosen a readings style in it (earlier, with its default style, the picture stayed). The app therefore leaves it closed after an upload unless asked otherwise. Closed, the animation kept playing.
Not run: a video sent to the cooler (it takes the same path as a GIF), more than 60 frames, a round longer than 65.5 s, a reboot with a picture stored, a MYSTIQUE of another revision or size.

## The protocol, as published by others
- 48-byte command: `AA 2E`, command byte, payload, `HIDC`, 16-bit sum.
- Pictures and GIFs are **stored on the cooler** and keep showing after the program closes. Each frame is a baseline JPEG (JFIF header, standard Huffman tables), 480×640, behind a 64-byte `DCLd` header with frame count (one byte), frame index and delay.
- No video format is documented: a video would have to be cut into a short run of frames.
- Rotation and brightness: command `0x02` (confirmed above). Live sensor screen: the host has to keep sending it.
- Erase (`0x14`) deletes the stored content; reported as needed before another upload.
- Open points: which endpoint takes picture data differs between the 240 and 360 reports; upload was verified on a 240 (Linux), the Windows driver in these projects does sensors and rotation only; we found no report of revision `0247`.
- One process at a time can hold the device, so the maker's program must be closed while another writes.

## Ways to do it in Mazesta
1. **Own driver over WinUSB** (recommended). Steps, each tried on the machine before the next: read status → brightness/rotation → one picture (erases what is on the screen: ask the owner first) → GIF → video as frames → live sensor screen from Mazesta's sensors. No firmware path is ever used.
2. **Open the maker's program** from Mazesta. No risk, no integration.
3. Driving the maker's window by UI automation: fragile, not recommended.

## Other brands
Wanted by the owner: the same capability for every cooler with a screen. Only the MYSTIQUE above has been run on a real machine; the ASUS Ryujin II and III below are driven from published research.

Each maker has its own protocol. liquidctl documents pictures/GIFs for NZXT Kraken (Z and 2023/2024 models; GIF not on 2023 firmware 2.x) and experimental uploads for MSI MPG Coreliquid. For Corsair, Lian Li, Thermalright and ID-COOLING the search found no confirmed open driver for their screens (it was not exhaustive).

## ASUS ROG Ryujin (2026-12-27; **no Ryujin was available: nothing here was run on a real one by us**)
Code: `RyujinProtocol`, `RyujinUpload`, `ScreenGif` (Core), `RyujinDevice`, `ArmouryCrate` (Hardware). Own code from the facts published by the projects below; none of theirs was copied.

| USB id (`0B05:`) | Model | In the app |
|---|---|---|
| `18AE` | Ryujin (first) | recognised, sent nothing: only its firmware query and fan duty are published, no picture |
| `1988` | Ryujin II, firmware `AURJ1-S750` | picture, GIF, video as GIF |
| `1AA2`, `1ADA` (White), `1ADE` (EVA) | Ryujin III, firmware `AURJ2-S750` | the same, and brightness |
| `1BCB` | Ryujin III Extreme (640x480) | recognised, sent nothing: only a live stream from the PC is published, and the sources disagree on its colour order |
| `1C76` | Ryujin IV | recognised, sent nothing |

- Messages: 65-byte HID reports opening with `EC` on interface 1; events open with `EE`. The file goes in 4096-byte pieces to bulk endpoint `0x01` of interface 0 (WinUSB). The screen is 320x240.
- The answer to the refresh (`71`) and the list of stored files (asked with `F1`) carry the same number; the list is told apart by not being empty.
- Order: own animation shown (`51`), refresh (`71 01 01`, event `12`), list (`F1`), place chosen (`72`), begin (`73 01`, event `13 00 01`), size (`7F 02`), pieces (event `14` after each, 130 ms rest after every fourth), end (`73 FF`, event `13 00 FF`), shown (`5D`/`60`, `51`). Only events count as confirmation; plain answers are sometimes missing.
- `EE 13 10 01` (not ready) is never asked again: the sources report that only cutting the power frees it.
- Places: III has sixteen for JPEG and sixteen for GIF, Armoury Crate uses 0 to 9, the app uses 15. On II only place 1, Armoury Crate's own, is known to work, so its picture there is replaced.
- Largest file 1.4 MB: captured from Armoury Crate on a II; on a III 400 KB is the most anyone reports. A larger animation is written with fewer colours, then with half the frames, at the same length.
- GIF: 320x240, whole frames, one colour table, endless, never interlaced (an interlaced one shows as four squashed copies). The coolers play no video file, so a video is cut into frames.
- Armoury Crate's two services are stopped while sending and always started again: they also drive the pump and the fans. The app never sends fan or pump messages.
- Not offered because nobody has confirmed it: turning the picture, brightness on a II, the live readings screen.
- **To check when a Ryujin comes in:** opening the bulk interface on Windows (two ways are tried), a JPEG, a small and a large GIF, removing, brightness, and whether Armoury Crate draws over the picture once it is back.

## Sources
Reuse needs the licence notice in `THIRD-PARTY-NOTICES.md` (MIT, or MIT/Apache-2.0).
- <https://github.com/NguyenPhan2810/deepcool-mystique-aio> (protocol record in `re/findings/`)
- <https://github.com/dinoyoshi/serial-lcd-panel-client/blob/main/docs/PROTOCOL_DEEPCOOL_MYSTIQUE.md>
- <https://github.com/gpteixeira/mystique-control>
- <https://github.com/cassianorcarneiro/deepcool-display-controller/blob/main/PROTOCOL.md>
- <https://github.com/liquidctl/liquidctl/blob/main/docs/kraken-x3-z3-guide.md>
- <https://github.com/liquidctl/liquidctl/blob/main/docs/msi-mpg-coreliquid-guide.md>
- Ryujin: <https://github.com/zaclanzon/ryujin-iii-lcd-linux>, <https://github.com/kuroame-dev/killryujin>, <https://github.com/marzliak/asus-rog-protocol-notes>, <https://github.com/luangrezende/case-canvas>, <https://github.com/vladulus/polylux>, <https://github.com/gabrielmaialva33/ryujin-lcd>, <https://github.com/therealarnold666/Ryujin-II-ez-drive>, <https://github.com/uijin-hong/asus-ryujin-controller>, <https://github.com/etreby/ryujin-lcd-studio>, <https://github.com/liquidctl/liquidctl/pull/914>, <https://github.com/liquidctl/liquidctl/pull/944>

## ASUS ROG Strix LC III LCD (0b05:1b4f, firmware AXLC2-S5F9-0105), 2026-12-29

One is in the development PC. Sources: [sebastian-leandro/strix-lcd](https://github.com/sebastian-leandro/strix-lcd) (facts only; it is GPL-3.0 and no code of
it is used here) and a static reading of ASUS's `AacAIOFanHal_x64.dll` 1.5.7 (classes `S5F9`, `AacS5F9`, `MultiMediaPlayer`; nothing of it was run).

- HID interface 1 takes 65-byte reports opening with EC, events open with EE, as on the Ryujin. The file goes over WinUSB interface 0, bulk OUT **02** (IN 82).
- Screen 480×480. Kinds of file for `72 01 <type> <slot>`: 0 AVI, 1 JPEG, 2 GIF. The storage table reports 32 AVI places, 32 JPEG places and **no GIF
  places**, so an animation has to be an AVI. 32 MB in all.
- Upload: `72 01 type slot`, `73 01` (event `EE 13 00 01`), `7F 02 size32` (reply `7F 00 00 10`), 4096-byte pieces each confirmed by `EE 14 00`, 50 ms rest,
  `73 FF` (`EE 13 00 FF`). Delete: `72 …`, `73 03`; `EE 13 10 03` means the player holds the file and it stays.
- Show a JPEG: `5D 00 01 11 01 slot 00 00 05`, `51 11 01 slot`. An AVI: `5D 00 01 14 01 slot 00 00 01`, `51 14 01 slot`. Built-in animation: `51 14 00 00`.
  `D0` reports what is shown (kind, source, slot).
- Display settings `DC`: rotation at bytes 3-4, brightness at bytes 5, 9 and 15 (written back with `5C 01`).

**What happened on the real cooler.** A JPEG works: uploaded, shown (`D0` reads `11 01 0F`) and seen by the owner on the screen. Brightness was set and read
back, and deleting the stored file works. A test AVI written by this app (MJPEG, 30 frames of 480×480 at 10 fps) was stored and accepted but **did not play**:
the picture stood still on ASUS's animation, no show command changed `D0`, deleting the file answered "in use", and a restart did not help — the cooler
had to be unplugged from the mains. **So the format of the AVI is not known; do not send a guessed one.** Until it is, the app sends a Strix stills only
(`RyujinModel.Film`).

**Where the format is.** ASUS's `ArmouryAIOSDK.dll` runs `..\AIOFanSDKAddOn\Gif2AviTool.exe` (`0 "in.gif" "out.avi"`, `3 "in.mp4" "out.avi"`, `4 "in" "out"
fps` to limit the frame rate, also crop, resize and rotate). The add-on (`AIOFanSDKAddOn` 1.1.2, listed as needed by this model's device page) was not
installed. An AVI that tool writes is what to upload first, unchanged, and then to copy.
