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
        Application.Run(new SetupForm());
    }
}
