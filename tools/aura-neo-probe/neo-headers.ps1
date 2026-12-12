param([string]$Log, [byte]$Byte2 = 0)
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
public static class N2 {
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr sec, uint d, uint f, IntPtr t);
  [DllImport("hid.dll", SetLastError=true)] static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] b, int n);
  static SafeFileHandle h;
  public static string Open(string path) { h = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); return h.IsInvalid ? "open failed " + Marshal.GetLastWin32Error() : "opened"; }
  public static string Send(byte[] r) { bool ok = HidD_SetOutputReport(h, r, r.Length); return ok ? "ok" : "FAILED err " + Marshal.GetLastWin32Error(); }
}
"@
function Out-Log($m) { $line = (Get-Date -Format 'HH:mm:ss') + ' ' + $m; $line; Add-Content -Path $Log -Value $line }
# Layout of draft MR !3810: report id 0x41, byte1 0x05, zone at byte 4, LED offset at byte 14, LED count at byte 16, RGB from byte 18 (15 LEDs a report).
function Direct([int]$zone, [int]$leds, [byte]$r, [byte]$g, [byte]$b) {
  $sent = 0; $res = @()
  while ($sent -lt $leds) {
    $n = [Math]::Min(15, $leds - $sent)
    $x = New-Object byte[] 64; $x[0] = 0x41; $x[1] = 0x05; $x[2] = $Byte2; $x[4] = [byte]$zone; $x[14] = [byte]$sent; $x[16] = [byte]$n
    for ($i = 0; $i -lt $n; $i++) { $x[18 + $i * 3] = $r; $x[19 + $i * 3] = $g; $x[20 + $i * 3] = $b }
    $res += [N2]::Send($x); $sent += $n; Start-Sleep -Milliseconds 20
  }
  "zone $zone x$leds : " + (($res | Select-Object -Unique) -join ',')
}
$path = '\\?\HID#VID_0B05&PID_1CD2&MI_01#8&26d4e152&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}'
Out-Log ("byte2 = $Byte2 ; open: " + [N2]::Open($path))
# the setup of MR !3726 (two initialize reports, a wait, the activation) in case direct colours need it
foreach ($o in 0, 1) { $x = New-Object byte[] 64; $x[0] = 0x41; $x[1] = 0x05; $x[2] = 0x01; $x[6] = $o; $x[8] = 1; Out-Log ("init $o : " + [N2]::Send($x)); Start-Sleep -Milliseconds 30 }
Start-Sleep -Milliseconds 2200
$act = New-Object byte[] 64; $act[0] = 0x41; $act[1] = 0x21; $act[3] = 1; Out-Log ('activate: ' + [N2]::Send($act)); Start-Sleep 1
$colours = @(@(255,0,0,'red'), @(0,255,0,'green'), @(0,0,255,'blue'), @(255,255,0,'yellow'), @(255,0,255,'magenta'))
Out-Log 'ALL 5 zones at once for 20 s: zone0 red, zone1 green, zone2 blue, zone3 yellow, zone4 magenta (45 LEDs each)'
for ($pass = 0; $pass -lt 2; $pass++) {
  for ($z = 0; $z -lt 5; $z++) { $c = $colours[$z]; Out-Log (Direct $z 45 $c[0] $c[1] $c[2]) }
  Start-Sleep 10
}
Out-Log 'all white 8 s'
for ($z = 0; $z -lt 5; $z++) { Out-Log (Direct $z 45 255 255 255) }
Start-Sleep 8
Out-Log 'done'
