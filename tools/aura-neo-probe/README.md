# Probes of the ASUS "NEO" Aura controller (USB 0B05:1CD2)

Scratch scripts used on 2026-12-12 on a TUF GAMING X870-PRO WIFI7 W NEO to find what the controller takes. They send lighting reports only (nothing is saved to the board) over
`HidD_SetOutputReport` on HID interface 1 (usage page FF0A). **They are not part of the app.** The device path in each script is this board's (`...&MI_01#8&26d4e152&0&0000#...`):
look up yours with `Get-PnpDevice -PresentOnly | ? InstanceId -match 'VID_0B05&PID_1CD2'` before running anything, and stop ASUS LightingService / ROG Live Service first.

| script | what it did | log |
|---|---|---|
| `probe.ps1`, `caps.ps1` | a 65-byte 0xEC `WriteFile` (refused, error 87) and the HID capabilities (usage page FF0A, 64 bytes in and out) | none |
| `neo-probe.ps1` | the logo sequence of OpenRGB !3726 (init, activation, GRB colours on outputs 0 and 1): accepted, **no light changed** on this board | `logs/neo-probe*.log` |
| `neo-headers.ps1` | the header layout of draft !3810 on zones 0-4 at once: the connected header showed blue, then white | `logs/neo-headers.log` |
| `neo-zones.ps1` | one zone at a time in "red": one green flash seen, so the byte order is probably GRB | `logs/neo-zones.log` |
| `neo-blink.ps1`, `neo-blink2.ps1` | zone N blinks N+1 times, to tell zones apart by counting | `logs/neo-blink*.log` |
