param([string]$Log)
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
public static class N3 {
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr sec, uint d, uint f, IntPtr t);
  [DllImport("hid.dll", SetLastError=true)] static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] b, int n);
  static SafeFileHandle h;
  public static string Open(string path) { h = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); return h.IsInvalid ? "open failed " + Marshal.GetLastWin32Error() : "opened"; }
  public static string Send(byte[] r) { bool ok = HidD_SetOutputReport(h, r, r.Length); return ok ? "ok" : "FAILED err " + Marshal.GetLastWin32Error(); }
}
"@
function Out-Log($m) { $line = (Get-Date -Format 'HH:mm:ss') + ' ' + $m; $line; Add-Content -Path $Log -Value $line }
function Direct([int]$zone, [int]$leds, [byte]$r, [byte]$g, [byte]$b) {
  $sent = 0; $res = @()
  while ($sent -lt $leds) {
    $n = [Math]::Min(15, $leds - $sent)
    $x = New-Object byte[] 64; $x[0] = 0x41; $x[1] = 0x05; $x[4] = [byte]$zone; $x[14] = [byte]$sent; $x[16] = [byte]$n
    for ($i = 0; $i -lt $n; $i++) { $x[18 + $i * 3] = $r; $x[19 + $i * 3] = $g; $x[20 + $i * 3] = $b }
    $res += [N3]::Send($x); $sent += $n; Start-Sleep -Milliseconds 20
  }
  ($res | Select-Object -Unique) -join ','
}
$path = '\\?\HID#VID_0B05&PID_1CD2&MI_01#8&26d4e152&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}'
Out-Log ('open: ' + [N3]::Open($path))
Out-Log 'all zones OFF (black) for 6 s'
for ($z = 0; $z -lt 6; $z++) { [void](Direct $z 45 0 0 0) }
Start-Sleep 6
for ($z = 0; $z -lt 6; $z++) {
  for ($o = 0; $o -lt 6; $o++) { if ($o -ne $z) { [void](Direct $o 45 0 0 0) } }
  Out-Log ("ONLY zone $z RED for 10 s : " + (Direct $z 45 255 0 0))
  Start-Sleep 10
}
Out-Log 'all zones OFF'
for ($z = 0; $z -lt 6; $z++) { [void](Direct $z 45 0 0 0) }
Out-Log 'done'
