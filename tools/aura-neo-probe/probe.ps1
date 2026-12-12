Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices; using System.Threading; using Microsoft.Win32.SafeHandles;
public static class H {
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr sec, uint d, uint f, IntPtr t);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool WriteFile(SafeFileHandle h, byte[] b, int n, out int w, IntPtr o);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool ReadFile(SafeFileHandle h, byte[] b, int n, out int r, IntPtr o);
  public static string Ask(string path, byte[] req) {
    var h = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
    if (h.IsInvalid) return "open failed " + Marshal.GetLastWin32Error();
    int w; bool ok = WriteFile(h, req, req.Length, out w, IntPtr.Zero);
    string res = "write " + ok + " " + w + "/" + req.Length + " err " + Marshal.GetLastWin32Error();
    var buf = new byte[65]; int r = 0; bool rd = false;
    var t = new Thread(() => { rd = ReadFile(h, buf, 65, out r, IntPtr.Zero); }); t.IsBackground = true; t.Start();
    if (!t.Join(1500)) return res + " | read timeout";
    return res + " | read " + rd + " " + r + ": " + BitConverter.ToString(buf, 0, 64);
  }
}
"@
$path = '\\?\HID#VID_0B05&PID_1CD2&MI_01#8&26d4e152&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}'
foreach ($cmd in 0x82, 0xB0) { $req = New-Object byte[] 65; $req[0]=0xEC; $req[1]=[byte]$cmd; "cmd 0x{0:X2}: {1}" -f $cmd, [H]::Ask($path, $req) }
