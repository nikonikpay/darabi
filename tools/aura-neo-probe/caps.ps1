Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
public static class C {
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr sec, uint d, uint f, IntPtr t);
  [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
  [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, out Caps c);
  [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
  [StructLayout(LayoutKind.Sequential)] public struct Caps { public ushort Usage, UsagePage, InputLen, OutputLen, FeatureLen; [MarshalAs(UnmanagedType.ByValArray, SizeConst=17)] public ushort[] Reserved; public ushort NLinkCaps, NInputButton, NInputValue, NInputData, NOutputButton, NOutputValue, NOutputData, NFeatureButton, NFeatureValue, NFeatureData; }
  public static string Get(string path) {
    var h = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
    if (h.IsInvalid) return "open failed " + Marshal.GetLastWin32Error();
    IntPtr p; if (!HidD_GetPreparsedData(h, out p)) return "no preparsed data";
    Caps c; HidP_GetCaps(p, out c); HidD_FreePreparsedData(p);
    return string.Format("usagePage 0x{0:X4} usage 0x{1:X2} input {2} output {3} feature {4}", c.UsagePage, c.Usage, c.InputLen, c.OutputLen, c.FeatureLen);
  }
}
"@
foreach ($mi in 'MI_01') {
  $path = '\\?\HID#VID_0B05&PID_1CD2&' + $mi + '#8&26d4e152&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}'
  "$mi : " + [C]::Get($path)
}
Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -match 'VID_0B05&PID_1CD2' } | ForEach-Object { $_.InstanceId + ' | ' + $_.Service }
