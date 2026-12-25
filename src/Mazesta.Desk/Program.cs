namespace Mazesta.Desk;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // the unpacked new release puts itself in place of the running one (see DeskUpdater); it takes no window and no single-instance lock, the program it starts does
        if (args is [DeskUpdater.ApplyArgument, var appDir, var pid] && int.TryParse(pid, out int id)) { DeskUpdater.Apply(appDir, id); return; }
        // what an AI program on this computer starts to work with the shop's records (Model Context Protocol, over its stdin and stdout); the program itself may be open beside it
        if (args is [Mazesta.Core.Ai.McpStdio.Argument]) { McpRelay.Run(Path.Combine(AppContext.BaseDirectory, Mazesta.Persistence.AppPaths.DataFolderName)); return; }
        using var single = new Mutex(true, @"Local\MazestaDesk", out bool first);
        if (!first && !args.Any(a => a.StartsWith("--selftest", StringComparison.Ordinal))) return;
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args.FirstOrDefault(a => a.StartsWith("--selftest", StringComparison.Ordinal))));
    }
}
