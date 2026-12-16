using System.ComponentModel; using System.Diagnostics;
namespace Mazesta.Setup;

/// <summary>A Windows restore point made before anything is installed, so a PC that misbehaves afterwards can be put back (also from the recovery screen when Windows does not start).</summary>
internal static class RestorePoint
{
    // System protection is switched on for the Windows drive when it is off (no point can be made otherwise). Windows skips a second point within 24 hours
    // unless the frequency value is 0, so it is 0 for this one and then put back. Checkpoint-Computer only warns when it makes nothing, hence the count.
    private const string Script = "$ErrorActionPreference='Stop';$k='HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore';$n='SystemRestorePointCreationFrequency';"
        + "Enable-ComputerRestore -Drive ($env:SystemDrive+'\\');$old=(Get-ItemProperty $k).$n;Set-ItemProperty $k $n 0 -Type DWord;$ok=$false;"
        + "try{$a=(Get-ComputerRestorePoint|Measure-Object SequenceNumber -Maximum).Maximum;Checkpoint-Computer -Description 'Mazesta Test' -RestorePointType APPLICATION_INSTALL;"
        + "$ok=(Get-ComputerRestorePoint|Measure-Object SequenceNumber -Maximum).Maximum -gt $a}"
        + "finally{if($null -eq $old){Remove-ItemProperty $k $n}else{Set-ItemProperty $k $n $old -Type DWord}};if($ok){exit 0};exit 2";

    /// <summary>True when a new restore point is there.</summary>
    public static bool Create()
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), $"-NoProfile -NonInteractive -Command \"{Script}\"") { UseShellExecute = false, CreateNoWindow = true };
        psi.EnvironmentVariables.Remove("PSModulePath");   // one inherited from PowerShell 7 keeps Windows PowerShell from finding its own modules
        try
        {
            using var p = Process.Start(psi)!;
            if (!p.WaitForExit(5 * 60 * 1000)) { try { p.Kill(); } catch (InvalidOperationException) { } return false; }
            return p.ExitCode == 0;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return false; }
    }
}
