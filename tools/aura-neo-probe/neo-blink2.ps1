param([string]$Log)
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
public static class N5 {
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr sec, uint d, uint f, IntPtr t);
  [DllImport("hid.dll", SetLastError=true)] static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] b, int n);
  static SafeFileHandle h;
  public static string Open(string path) { h = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); return h.IsInvalid ? "open failed " + Marshal.GetLastWin32Error() : "opened"; }
  public static string Send(byte[] r) { bool ok = HidD_SetOutputReport(h, r, r.Length); return ok ? "ok" : "FAILED err " + Marshal.GetLastWin32Error(); }
}
"@
function Out-Log($m) { $line = (Get-Date -Format 'HH:mm:ss') + ' ' + $m; $line; Add-Content -Path $Log -Value $line }
function Direct([int]$zone, [int]$leds, [byte]$a, [byte]$b, [byte]$c) {
  $sent = 0; $res = @()
  while ($sent -lt $leds) {
    $n = [Math]::Min(15, $leds - $sent)
    $x = New-Object byte[] 64; $x[0] = 0x41; $x[1] = 0x05; $x[4] = [byte]$zone; $x[14] = [byte]$sent; $x[16] = [byte]$n
    for ($i = 0; $i -lt $n; $i++) { $x[18 + $i * 3] = $a; $x[19 + $i * 3] = $b; $x[20 + $i * 3] = $c }
    $res += [N5]::Send($x); $sent += $n; Start-Sleep -Milliseconds 15
  }
  ($res | Select-Object -Unique) -join ','
}
$path = '\\?\HID#VID_0B05&PID_1CD2&MI_01#8&26d4e152&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}'
Out-Log ('open: ' + [N5]::Open($path))
for ($z = 0; $z -lt 6; $z++) { [void](Direct $z 60 0 0 0) }
Start-Sleep 4
$plan = @(@(0,1), @(3,2), @(4,3))
foreach ($p in $plan) {
  $z = $p[0]; $n = $p[1]
  Out-Log ("zone $z : $n blink(s) starting")
  for ($k = 0; $k -lt $n; $k++) { [void](Direct $z 60 255 255 255); Start-Sleep -Milliseconds 800; [void](Direct $z 60 0 0 0); Start-Sleep -Milliseconds 800 }
  Start-Sleep 8
}
Out-Log 'done (everything off)'
