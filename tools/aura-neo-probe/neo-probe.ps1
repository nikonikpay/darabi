param([string]$Log)
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
public static class N {
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr sec, uint d, uint f, IntPtr t);
  [DllImport("hid.dll", SetLastError=true)] static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] b, int n);
  static SafeFileHandle h;
  public static string Open(string path) { h = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); return h.IsInvalid ? "open failed " + Marshal.GetLastWin32Error() : "opened"; }
  public static string Send(byte[] r) { bool ok = HidD_SetOutputReport(h, r, r.Length); return ok ? "ok" : "FAILED err " + Marshal.GetLastWin32Error(); }
}
"@
function Out-Log($m) { $line = (Get-Date -Format 'HH:mm:ss') + ' ' + $m; $line; Add-Content -Path $Log -Value $line }
function Report([byte]$output, [bool]$init, [byte]$g = 0, [byte]$r = 0, [byte]$b = 0) {
  $x = New-Object byte[] 64; $x[0] = 0x41; $x[1] = 0x05; $x[2] = 0x01; $x[6] = $output
  if ($init) { $x[8] = 1 } else { $x[16] = 1; $x[18] = $g; $x[19] = $r; $x[20] = $b }
  $x
}
function Colour($name, $r, $g, $b) {
  foreach ($o in 0, 1) { Out-Log ("colour $name output $o : " + [N]::Send((Report $o $false $g $r $b))); Start-Sleep -Milliseconds 30 }
}
$path = '\\?\HID#VID_0B05&PID_1CD2&MI_01#8&26d4e152&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}'
Out-Log ('open: ' + [N]::Open($path))
foreach ($o in 0, 1) { Out-Log ("init output $o : " + [N]::Send((Report $o $true))); Start-Sleep -Milliseconds 30 }
Start-Sleep -Milliseconds 2200
$act = New-Object byte[] 64; $act[0] = 0x41; $act[1] = 0x21; $act[3] = 1
Out-Log ('activate: ' + [N]::Send($act)); Start-Sleep -Milliseconds 1000
Out-Log 'RED for 10 s';   Colour 'red' 255 0 0;   Start-Sleep 10
Out-Log 'GREEN for 10 s'; Colour 'green' 0 255 0; Start-Sleep 10
Out-Log 'BLUE for 10 s';  Colour 'blue' 0 0 255;  Start-Sleep 10
Out-Log 'WHITE for 5 s';  Colour 'white' 255 255 255; Start-Sleep 5
Out-Log 'done'
