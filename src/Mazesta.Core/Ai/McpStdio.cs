using System.Collections.Concurrent; using System.Text; using System.Text.Json; using System.Text.Json.Nodes;
namespace Mazesta.Core.Ai;

/// <summary>
/// The stdio side of the Model Context Protocol, as the AI programs on this computer (Claude Desktop, Claude Code, Codex) start it: one JSON-RPC message a line in, one answer
/// a line out, nothing else on the output. Requests run side by side, so a reading is not held up by a test; a cancelled one ends its own work. The test app's relay
/// (the tray's exe) and the staff program each give it their own way to answer.
/// </summary>
public static class McpStdio
{
    public const string Argument = "--mcp";
    private static readonly UTF8Encoding Utf8 = new(false);

    /// <param name="answer">Answers one request (its line as it came), or throws: the message then goes back as the request's error.</param>
    public static async Task RunAsync(Stream input, Stream output, Func<string, CancellationToken, Task<string?>> answer)
    {
        using var reader = new StreamReader(input, Utf8); using var gate = new SemaphoreSlim(1, 1); using var all = new CancellationTokenSource();
        var open = new ConcurrentDictionary<string, CancellationTokenSource>(); var work = new ConcurrentDictionary<Task, byte>();
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            if (line.Trim().Length == 0) continue;
            JsonNode? m; try { m = JsonNode.Parse(line); } catch (JsonException) { await Write(Error(null, -32700, "Parse error")).ConfigureAwait(false); continue; }
            if (m is not JsonObject o) { await Write(Error(null, -32600, "Invalid request")).ConfigureAwait(false); continue; }
            if (o["id"] is not { } id)   // a notification: only a cancel means anything here
            {
                if (Text(o["method"]) == "notifications/cancelled" && (o["params"] as JsonObject)?["requestId"] is { } r && open.TryGetValue(r.ToJsonString(), out var c)) try { c.Cancel(); } catch (ObjectDisposedException) { }
                continue;
            }
            var task = One(line, id.DeepClone()); work[task] = 0; _ = task.ContinueWith(t => work.TryRemove(t, out _), TaskScheduler.Default);
        }
        // The program that started this has closed its side: what is nearly done may still be read, the rest is stopped.
        await Task.WhenAny(Task.WhenAll(work.Keys), Task.Delay(TimeSpan.FromSeconds(5))).ConfigureAwait(false);
        all.Cancel(); await Task.WhenAny(Task.WhenAll(work.Keys), Task.Delay(TimeSpan.FromSeconds(2))).ConfigureAwait(false);

        async Task One(string line, JsonNode id)
        {
            string key = id.ToJsonString(); using var cts = CancellationTokenSource.CreateLinkedTokenSource(all.Token); open[key] = cts;
            try
            {
                string? reply;
                try { reply = await answer(line, cts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (cts.IsCancellationRequested) { return; }   // cancelled: the protocol wants no answer
                catch (Exception e) when (e is not OutOfMemoryException) { reply = Error(id, -32603, e.Message); }
                if (reply is not null) await Write(reply).ConfigureAwait(false);
            }
            finally { open.TryRemove(key, out _); }
        }
        async Task Write(string s)
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try { await output.WriteAsync(Utf8.GetBytes(s.ReplaceLineEndings("") + "\n")).ConfigureAwait(false); await output.FlushAsync().ConfigureAwait(false); }
            catch (IOException) { }   // nobody reads any more
            finally { gate.Release(); }
        }
    }

    public static string? Text(JsonNode? n) => n is JsonValue v && v.TryGetValue(out string? s) ? s : null;
    public static string Error(JsonNode? id, int code, string message) => new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["error"] = new JsonObject { ["code"] = code, ["message"] = message } }.ToJsonString();
}
