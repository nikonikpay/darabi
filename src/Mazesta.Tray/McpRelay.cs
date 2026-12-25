using System.IO.Pipes; using System.Text; using Mazesta.Core.Ai; using Mazesta.Diagnostics.Ai; using Mazesta.Persistence;
namespace Mazesta.Tray;

/// <summary>
/// <c>MazestaTray.exe --mcp</c>: what an AI program on this computer starts to reach the app. It has no window and no administrator rights (the tray's manifest asks for none); each
/// request goes to the running app over its pipe and the answer comes back. While the app is closed, it still says what the app offers, and a call answers that the app has to be opened.
/// </summary>
internal static class McpRelay
{
    public static void Run()
    {
        using var mark = new Mutex(false, Mazesta.Core.Tray.OverlaySignals.RelayMutex + Environment.ProcessId);
        string kept = Path.Combine(AppPaths.Detect().DataRoot, McpServer.FileName);
        McpStdio.RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput(), async (line, ct) =>
        {
            using var pipe = new NamedPipeClientStream(".", McpServer.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            try { await pipe.ConnectAsync(500, ct).ConfigureAwait(false); }
            catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
            {
                string? file = null; try { file = File.ReadAllText(kept); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
                return await McpServer.Offline(file, file is null ? "The AI connection is switched off in Mazesta. Ask the user to switch it on (Settings, AI connection), then to restart this AI program."
                    : "Mazesta is not open. Ask the user to open it, then call again.").HandleAsync(line, ct).ConfigureAwait(false);
            }
            await pipe.WriteAsync(new UTF8Encoding(false).GetBytes(line + "\n"), ct).ConfigureAwait(false);
            using var reader = new StreamReader(pipe, Encoding.UTF8);
            return await reader.ReadLineAsync(ct).ConfigureAwait(false) is { Length: > 0 } answer ? answer : throw new IOException("Mazesta was closed before it answered.");
        }).GetAwaiter().GetResult();
    }
}
