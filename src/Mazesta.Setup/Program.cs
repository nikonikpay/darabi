namespace Mazesta.Setup;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        // The app is 64-bit only: installed on 32-bit Windows it would neither start nor uninstall (the uninstaller is the app).
        if (!Environment.Is64BitOperatingSystem) { MessageBox.Show(SetupText.Needs64, SetupText.Title, MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
        // Below Windows 10 2004 nothing is installed: the sensor driver has blue-screened at every start on 1809 to 1909. (The manifest makes OSVersion true.)
        if (Environment.OSVersion.Version.Build < 19041) { MessageBox.Show(SetupText.OldWindows, SetupText.Title, MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
        Application.Run(new SetupForm());
    }
}
