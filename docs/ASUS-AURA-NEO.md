# ASUS "NEO" boards (USB 0B05:1CD2): found, not controllable yet

Checked 2026-12-12 on a TUF GAMING X870-PRO WIFI7 W NEO (Ryzen 9 9950X). The lights page listed only the memory; the board was missing.

## What is there

* Windows lists the board's lights controller as `USB\VID_0B05&PID_1CD2` ("AURA LED Controller": a WinUSB interface 0 and a HID interface 1).
* HID interface 1 reports usage page `0xFF0A`, usage 1, input and output 64 bytes (report id plus 63) and no feature report. The older Aura
  controllers (`18F3`, `1939`, `19AF`, `1AA6`, `1BED`) use usage page `0xFF72` and 65-byte `0xEC` reports, so this is another protocol: adding the
  id to the old detector would send it the wrong commands. A 65-byte `0xEC` `WriteFile` is refused by Windows (error 87) and reaches nothing.
* The bundled OpenRGB (pipeline build f899bc88, 2026-11-24) sees the HID device in its log and registers no controller for it, so only the memory comes up.

## What OpenRGB has (checked against GitLab, 2026-12-12)

* Release 1.1 (2026-10-16) and `master` (2026-12-11) have no controller for `1CD2`. The Aura detector list stops at `1BED`.
* Open requests: [#5656 TUF GAMING B850-PRO WIFI7 W NEO](https://gitlab.com/CalcProgrammer1/OpenRGB/-/work_items/5656), [#6046 ROG STRIX B850-F NEO](https://gitlab.com/CalcProgrammer1/OpenRGB/-/issues/6046) (with `.pcapng` captures of Armoury Crate), #5688, #5971.
* Open merge requests, none merged: [!3726](https://gitlab.com/CalcProgrammer1/OpenRGB/-/merge_requests/3726) (ROG logo only, static colour, verified on one ROG STRIX B850-F board) and
  [!3810](https://gitlab.com/CalcProgrammer1/OpenRGB/-/merge_requests/3810) (draft, three ARGB headers, debug prints left in). They disagree on the report layout, so neither counts as verified for a TUF board.
  !3726 uses control `SET_REPORT` of a 64-byte buffer, report id `0x41`, `0x05` in byte 1, the output in byte 6, GRB at bytes 18–20, and a setup of two `initialize` reports,
  a 2.2 s wait and an activation report (`0x41 0x21`, byte 3 = 1).

## What was found on the board (2026-12-12, TUF GAMING X870-PRO WIFI7 W NEO; scripts and logs in `tools/aura-neo-probe/`)

* The logo sequence of !3726 is accepted by the controller (every report `ok`) and **changes nothing**: this board has no ROG logo to light.
* The layout of draft !3810 drives the ARGB headers: `HidD_SetOutputReport` of a 64-byte buffer, byte 0 `0x41`, byte 1 `0x05`, zone in byte 4, LED offset in byte 14,
  LED count in byte 16 (15 LEDs a report at most), colours from byte 18, three bytes a LED.
* Seen by eye with one device on one header: on **ADD_GEN2_1** zones 0, 3 and 4 lit it; on **ADD_GEN2_2** zone 1 lit it. So zone 0 is header 1 and zone 1 is header 2; zone 2 is
  presumably header 3 (not yet seen). Zones 3 and 4 also lit header 1 and are not understood: **write zones 0-2 only**.
* Colour order is probably GRB (a "red" report showed green once; blue and white were as sent). Still to confirm with one byte at a time.
* Not yet checked: whether a cold boot needs any setup report (these tests ran without the logo setup of !3726 only in the later ones), and sleep and wake.

## What the app does now

* **The three ARGB headers are driven by the app itself** (`src/Mazesta.Hardware/Rgb/AsusAuraNeo.cs`, wired into `OpenRgbClient` with the index `AsusAuraNeo.Base`, which the server never uses). The board shows on the
  lights page with three zones, `ADD_GEN2_1` to `ADD_GEN2_3`, one per-LED "Direct" mode; colours, the app's effects, the length of each strip and the scene all work through the code that already
  serves the other parts. Only the one report above is sent, to zones 0-2, and only when HID interface 1 reports usage page FF0A and 64-byte reports. Colours go out green-red-blue.
* A header has 60 LEDs until the user says otherwise (the "Detect" button of the page, or the number): with a strip shorter than that a rainbow shows as one colour, because the part of the
  spectrum that reaches the LEDs there is narrow. Headers with nothing plugged in are written to and nothing happens.
* If a driver of OpenRGB's lists the controller one day, its device wins and ours is left out. If the HID interface is not what was seen, the lights page says "found, not supported yet" (`RgbUnlisted`).
* Verified on a TUF GAMING X870-PRO WIFI7 W NEO with one fan on header 1, 2 or 3: colours, the rainbow, and `--selftest=lights` (the headers device lights, the effects and a spectrum run on it, it is put back).
  **Not verified:** the board's other zones and the ROG logo of other NEO boards (nothing is sent there), sleep and wake, other boards with this controller (said so in the device's description).
