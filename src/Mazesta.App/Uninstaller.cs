using System.Diagnostics; using System.Windows.Forms;
using Mazesta.Core.Tray; using Mazesta.Desktop.Localization; using Mazesta.Hardware.Lhm; using Mazesta.Persistence; using Microsoft.Win32;
namespace Mazesta.App;

/// <summary>
/// "Uninstall" for a copy that MazestaTestSetup put on the computer (Settings › Apps › Installed apps runs <c>Mazesta.exe --uninstall</c>). It
/// only acts on the folder the setup recorded for this very exe, so a portable copy or a developer's build is never touched. It asks whether the data
/// (settings, reports, history: <c>%LocalAppData%\Mazesta Test</c>, or the Data folder of a copy the earlier per-user setup made) goes too - by default it
/// stays, so a later install picks it up - stops the tray and OpenRGB, takes out the PawnIO driver the app installed, removes its start-up task, shortcuts
/// and the entry in Installed apps, then hands the deleting of the folder to a hidden PowerShell that waits for this process to end (a running exe cannot delete itself).
/// </summary>
internal static class Uninstaller
{
    public const string Argument = "--uninstall", UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MazestaTest", ShortcutName = "Mazesta Test";

    public static int Run()
    {
        string dir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        RegistryKey? hive = Recorded(RegistryHive.LocalMachine, dir) ? Registry.LocalMachine : Recorded(RegistryHive.CurrentUser, dir) ? Registry.CurrentUser : null;
        if (hive is null) { Say(Loc.Get("Uninstall_NotInstalled"), MessageBoxIcon.Information); return 1; }
        if (MessageBox.Show(Loc.Get("Uninstall_Ask"), Loc.Get("Uninstall_Title"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 0;
        // Yes: the data goes too; No: it stays; Cancel: nothing changes.
        var data = MessageBox.Show(Loc.Get("Uninstall_Data"), Loc.Get("Uninstall_Title"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (data == DialogResult.Cancel) return 0;
        bool deleteData = data == DialogResult.Yes, installedMode = File.Exists(Path.Combine(dir, AppPaths.InstalledMarker));
        if (!CloseRunning(dir)) { Say(Loc.Get("Uninstall_Running"), MessageBoxIcon.Warning); return 1; }
        TellSite(deleteData);

        // The driver the app put in (the signed PawnIO setup it carries); it is removed with the app, as the app is what installed it.
        string pawn = Path.Combine(dir, "Redist", PawnIoDriver.SetupFileName);
        if (File.Exists(pawn) && PawnIoDriver.IsInstalled())
            try { using var p = Process.Start(new ProcessStartInfo(pawn, "-uninstall -silent") { CreateNoWindow = true, UseShellExecute = false }); p?.WaitForExit(120_000); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        try { using var p = Process.Start(new ProcessStartInfo("schtasks.exe", StartupTask.DeleteArguments()) { CreateNoWindow = true, UseShellExecute = false }); p?.WaitForExit(10000); }
        catch (System.ComponentModel.Win32Exception) { }
        using (var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)) run?.DeleteValue(Mazesta.Core.Wallpaper.WallpaperSignals.RunValue, false);
        foreach (var desktop in new[] { Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.DesktopDirectory })
            try { File.Delete(Path.Combine(Environment.GetFolderPath(desktop), ShortcutName + ".lnk")); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (var programs in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs })
            try { Directory.Delete(Path.Combine(Environment.GetFolderPath(programs), ShortcutName), true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Mazesta.Diagnostics.Windows.ShieldShellMenu.RemoveAll(); Mazesta.Diagnostics.Windows.FileShellMenu.RemoveAll();   // the right-click entries the app added for this user
        try { hive.DeleteSubKeyTree(UninstallKey, false); } catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { }

        // Deleted after this process ends. Only the program folder's own contents are removed, and the data only when the user said so.
        string q = dir.Replace("'", "''"), profile = Path.GetDirectoryName(AppPaths.InstalledDataRoot())!.Replace("'", "''");
        string script = $"Start-Sleep -Seconds 3; Get-ChildItem -LiteralPath '{q}' -Force | " + (deleteData || installedMode ? "" : "Where-Object Name -ne 'Data' | ") + "Remove-Item -Recurse -Force -ErrorAction SilentlyContinue; "
            + (deleteData || installedMode ? $"Remove-Item -LiteralPath '{q}' -Force -ErrorAction SilentlyContinue; " : "")
            + (deleteData && installedMode ? $"Remove-Item -LiteralPath '{profile}' -Recurse -Force -ErrorAction SilentlyContinue" : "");
        Process.Start(new ProcessStartInfo("powershell.exe") { ArgumentList = { "-NoProfile", "-WindowStyle", "Hidden", "-Command", script }, CreateNoWindow = true, UseShellExecute = false });
        Say(Loc.Get(deleteData ? "Uninstall_Done" : "Uninstall_DoneKept"), MessageBoxIcon.Information);
        return 0;
    }

    /// <summary>Ends what still runs from the installed folder: the tray first, so it cannot bring the app back, then the app (it may have no window to close
    /// by hand: fans held, the overlay, or a stuck start) and its OpenRGB. Copies elsewhere, and an OpenRGB of the user's own, are left alone.</summary>
    private static bool CloseRunning(string dir)
    {
        bool closed = true;
        foreach (var name in new[] { "MazestaTray", "Mazesta", "OpenRGB" })
            foreach (var p in Process.GetProcessesByName(name))
                using (p)
                {
                    if (p.Id == Environment.ProcessId) continue;
                    try
                    {
                        if (p.MainModule?.FileName.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) != true) continue;
                        if (p.CloseMainWindow() && p.WaitForExit(4000)) continue;
                        p.Kill(); closed &= p.WaitForExit(5000);
                    }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { closed &= p.HasExited; }
                }
        return closed;
    }

    /// <summary>
    /// With the usage statistics on, the site hears that this installation was removed (its random id, the version, and whether the data went too), so the
    /// shop can count uninstalls. Nothing else is sent; no internet or no plugin only means the site does not hear of it. Waits a few seconds at most.
    /// </summary>
    private static void TellSite(bool deleteData)
    {
        try
        {
            var paths = Program.DetectPaths(out _);
            string cfg = Path.Combine(paths.ConfigDir, "appconfig.json"), lang = "fa";
            if (File.Exists(cfg))
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(cfg));
                if (doc.RootElement.TryGetProperty("usageReport", out var on) && on.ValueKind == System.Text.Json.JsonValueKind.False) return;
                if (doc.RootElement.TryGetProperty("language", out var l) && l.GetString() is { Length: > 0 } code) lang = code;
            }
            var log = new UsageLog(paths);
            var body = new System.Text.Json.Nodes.JsonObject { ["install"] = log.InstallId, ["app"] = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "",
                ["edition"] = WebBridge.Staff ? "company" : "users", ["language"] = lang,
                ["events"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["at"] = DateTimeOffset.UtcNow.ToString("O"), ["k"] = "app.uninstall", ["d"] = new System.Text.Json.Nodes.JsonObject { ["deleteData"] = deleteData } }) };
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
            new Mazesta.Persistence.Updates.SiteClient(AppUpdater.Api, http).SendUsageAsync(body.ToJsonString(), CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or Mazesta.Persistence.Updates.SiteException) { }
    }

    private static bool Recorded(RegistryHive h, string dir)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(h, RegistryView.Registry64); using var key = root.OpenSubKey(UninstallKey);
            return key?.GetValue("InstallLocation") is string where && string.Equals(Path.GetFullPath(where).TrimEnd(Path.DirectorySeparatorChar), dir, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    private static void Say(string text, MessageBoxIcon icon) => MessageBox.Show(text, Loc.Get("Uninstall_Title"), MessageBoxButtons.OK, icon);
}
