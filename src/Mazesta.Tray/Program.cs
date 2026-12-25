using Mazesta.Persistence;
using Mazesta.Tray;
namespace Mazesta.Tray;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Explorer's right-click entry for one file: started without administrator rights (the manifest asks for none), it hands the path over and ends
        if (args.Length == 3 && args[0] == Mazesta.Core.Tray.ShellFiles.Argument) { Shell.ShellInbox.Send(args[1], args[2]); return; }
        // The live wallpaper: a process of its own, without administrator rights (see Wallpaper/WallpaperHost)
        if (args.Length == 1 && args[0] == Mazesta.Core.Wallpaper.WallpaperSignals.Argument) { Wallpaper.WallpaperHost.Run(); return; }
        // The search's preview of a file, made without administrator rights (see FileSearch/FilePicture)
        if (args.Length == 4 && args[0] == FileSearch.FilePicture.Argument) { FileSearch.FilePicture.Run(args[1], args[2], int.TryParse(args[3], out int size) ? Math.Clamp(size, 32, 2048) : 480); return; }
        // What an AI program on this computer starts to reach the app (Model Context Protocol, over its stdin and stdout)
        if (args.Length == 1 && args[0] == Mazesta.Core.Ai.McpStdio.Argument) { McpRelay.Run(); return; }
        // Every other start needs the rights for the sensors and the drives' tables: the logon task and the app start it elevated; a plain double-click asks once.
        if (!new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas", WorkingDirectory = AppContext.BaseDirectory })?.Dispose(); }
            catch (System.ComponentModel.Win32Exception) { }   // declined
            return;
        }
        // One tray per user session: a second launch just exits.
        using var single = new Mutex(true, @"Local\MazestaTray", out bool first);
        if (!first) return;
        // Same appconfig.json the Desktop app writes; read-only (see TrayIntervals), so a corrupt or missing file just means the defaults.
        var paths = AppPaths.Detect(); TrayText.Watch(paths.ConfigFile);
        var intervals = TrayIntervals.Read(paths.ConfigFile);
        ApplicationConfiguration.Initialize(); ToolStripManager.Renderer = new MenuLook();
        // a late callback into a window that has just closed must not show the system's error box in a tray program: it goes to a log
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => { try { File.AppendAllText(Path.Combine(paths.DataRoot, "logs", "tray-errors.log"), $"{DateTime.Now:s} {e.Exception}\r\n\r\n"); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } };
        // a language change in the app is noticed when the menu is opened: the tray then starts over, so its menu and windows speak the new language
        while (true)
        {
            var tray = new TrayContext(intervals, TrayCheckLog.FileIn(paths), paths);
            Application.Run(tray);
            bool again = tray.Restart; tray.Dispose();
            if (!again) break;
        }
    }
}
