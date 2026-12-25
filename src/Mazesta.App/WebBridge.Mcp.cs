using System.IO; using System.IO.Pipes; using System.Security.AccessControl; using System.Security.Principal; using System.Text; using System.Text.Json;
using Mazesta.Core.Ai; using Mazesta.Desktop.Localization; using Mazesta.Diagnostics.Ai; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>A call is answered within this, with its result or a job number: the AI programs give up on a call after a minute or a few.</summary>
    private static readonly TimeSpan McpPatience = TimeSpan.FromSeconds(40), McpAnswerIn = TimeSpan.FromMinutes(2);
    private TaskCompletionSource<bool>? _mcpAsked; private readonly SemaphoreSlim _mcpAsk = new(1, 1);

    /// <summary>
    /// The connection for AI programs on this computer (Model Context Protocol): off until the user switches it on. They get the assistant's own tools and nothing more, over a pipe only this
    /// Windows user can open, through the small relay they start (<c>MazestaTray.exe --mcp</c>). It lives with the window. A run or a change is asked about on the screen first
    /// (<see cref="AskForMcp"/>).
    /// </summary>
    private void RegisterMcp(IReadOnlyList<AiTool> tools)
    {
        string file = Path.Combine(_paths.DataRoot, McpServer.FileName); CancellationTokenSource? on = null; McpServer? server = null; string? last = null; DateTimeOffset? lastAt = null; string? error = null;
        object State() => new { on = _config.McpEnabled, noAsk = _config.McpRunWithoutAsking, exe = Path.Combine(AppContext.BaseDirectory, "MazestaTray.exe"), last, lastAt = lastAt?.ToLocalTime().ToString("HH:mm"), error };
        void Start()
        {
            error = null; on = new CancellationTokenSource();
            string instructions = "Mazesta Test: hardware monitoring, tests and benchmarks of the Windows computer this runs on. Read with the tools and answer from what they return; a value that is missing was not measured - "
                + "say so, never guess. A test that did not run, was cancelled or is unsupported is never a pass. Tests, benchmarks and changes are confirmed by the user on the computer's screen; one that takes long is answered "
                + "with a job number: call get_job until it is done. Where a tool speaks of the chat or the page, it is the app's window. Answer in the user's language. The app's pages: " + AppGuide.PageList(Loc.Get);
            server = new McpServer(System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "", instructions, tools, McpPatience,
                name => { last = name; lastAt = DateTimeOffset.Now; _log.LogInformation("AI connection: {Tool}", name); PushSoon("mcp", State); });
            try { File.WriteAllText(file, server.Describe()); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log.LogWarning(e, "The AI connection's list could not be kept"); }
            _ = ServeAsync(server, on.Token);
        }
        void Stop() { on?.Cancel(); server?.StopAll(); on = null; server = null; }
        async Task ServeAsync(McpServer s, CancellationToken ct)
        {
            // The app is elevated and the AI programs are not: the pipe lets this Windows user in by name, and nobody over the network.
            var who = new PipeSecurity(); using var me = WindowsIdentity.GetCurrent();
            who.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            who.AddAccessRule(new(me.User!, PipeAccessRights.ReadWrite, AccessControlType.Allow)); who.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
            try
            {
                for (bool first = true; ; first = false)
                {
                    var pipe = NamedPipeServerStreamAcl.Create(McpServer.PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | (first ? PipeOptions.FirstPipeInstance : 0), 0, 0, who);
                    try { await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false); } catch { pipe.Dispose(); throw; }
                    _ = OneAsync(s, pipe, ct);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { error = e.Message; _log.LogWarning(e, "The AI connection could not be opened"); PushSoon("mcp", State); }
        }
        // One request a connection: one that is dropped while waiting (the user stopped the AI) is cancelled.
        async Task OneAsync(McpServer s, NamedPipeServerStream pipe, CancellationToken ct)
        {
            using (pipe)
                try
                {
                    using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, leaveOpen: true); using var gone = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    if (await reader.ReadLineAsync(ct).ConfigureAwait(false) is not { } line) return;
                    _ = Task.Run(async () => { try { await reader.ReadLineAsync(gone.Token).ConfigureAwait(false); } catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException) { } try { gone.Cancel(); } catch (ObjectDisposedException) { } }, CancellationToken.None);
                    if (await s.HandleAsync(line, gone.Token).ConfigureAwait(false) is { } reply) { await pipe.WriteAsync(new UTF8Encoding(false).GetBytes(reply + "\n"), ct).ConfigureAwait(false); await pipe.FlushAsync(ct).ConfigureAwait(false); }
                }
                catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException) { }
        }

        Method("mcp.state", _ => State());
        Method("mcp.set", p =>
        {
            bool value = Bool(p, "value");
            if (Str(p, "field") == "noAsk") _config.McpRunWithoutAsking = value;
            else if (_config.McpEnabled != value)
            {
                // the flash-drive copy has no tray exe, so there is nothing for an AI program to start
                if (value && !File.Exists(Path.Combine(AppContext.BaseDirectory, "MazestaTray.exe"))) throw new InvalidOperationException(Loc.Get("Settings_Tray_ExeNotFound"));
                _config.McpEnabled = value; if (value) Start(); else { Stop(); try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
            }
            _store.Save(_config); return State();
        });
        Method("mcp.answer", p => { _mcpAsked?.TrySetResult(Bool(p, "value")); return null; });
        if (_config.McpEnabled) Start();
        _cleanup.Add(Stop);
    }

    /// <summary>The question before a run or a change an AI program asks for: in the app's own window, brought in front, and "no" when nobody answers. One question at a time.</summary>
    private async Task<bool[]?> AskForMcp(string kind, IReadOnlyList<(string Name, string Duration)> items, CancellationToken ct)
    {
        if (_config.McpRunWithoutAsking && kind is ("tests" or "benchmark")) return [.. items.Select(_ => true)];
        await _mcpAsk.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var answer = _mcpAsked = new(TaskCreationOptions.RunContinuationsAsynchronously);
            await _window.Dispatcher.InvokeAsync(() => { _window.BringForward(); Push("mcpAsk", new { kind, items = items.Select(i => new { name = i.Name, duration = i.Duration }) }); });
            using var stop = ct.Register(() => answer.TrySetCanceled(ct));
            try { return await answer.Task.WaitAsync(McpAnswerIn, CancellationToken.None).ConfigureAwait(false) ? [.. items.Select(_ => true)] : null; }
            catch (TimeoutException) { throw new InvalidOperationException("nobody answered the question on the computer's screen within 2 minutes; nothing was started or changed"); }
        }
        finally { _mcpAsked = null; Push("mcpAsk", null); _mcpAsk.Release(); }
    }
}
