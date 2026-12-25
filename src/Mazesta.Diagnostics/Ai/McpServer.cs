using System.Collections.Concurrent; using System.Text.Encodings.Web; using System.Text.Json; using System.Text.Json.Nodes; using Mazesta.Core.Ai;
namespace Mazesta.Diagnostics.Ai;

/// <summary>
/// The Model Context Protocol's requests answered over the assistant's own tools (<see cref="AiTool"/>), with no I/O of its own: the app serves it on a pipe, and the relay the AI
/// programs start answers from a kept copy while the app is closed (<see cref="Offline"/>). An AI program gives a call a minute or a few, and a test may take longer: a call not
/// done within <paramref name="patience"/> is answered with a job number, and its result is read with <c>get_job</c>.
/// </summary>
public sealed class McpServer(string version, string instructions, IReadOnlyList<AiTool> tools, TimeSpan patience, Action<string>? onCall = null)
{
    /// <summary>The pipe between the relay and the app (one app runs at a time, so one name).</summary>
    public const string PipeName = "Mazesta.Mcp";
    /// <summary>The kept copy of the tools' list, in Data; it is there while the connection is switched on.</summary>
    public const string FileName = "mcp.json";
    private static readonly string[] Versions = ["2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05"];
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };   // Persian as it is: escaped it costs the model several times the tokens
    private const int KeptJobs = 20;

    private sealed record Job(int Id, string Tool, Task<(string Result, bool Ok)> Work, CancellationTokenSource Stop);
    private readonly ConcurrentDictionary<int, Job> _jobs = new(); private int _lastJob;

    private static readonly JsonArray JobTools =
    [
        Definition("get_job", "The result of a call that was answered with a job number (a test, a benchmark, or a question still open on the screen). Waits a while for it; while it still runs, call again.", JobSchema()),
        Definition("cancel_job", "Stops a call that was answered with a job number.", JobSchema()),
    ];
    private static JsonObject JobSchema() => (JsonObject)JsonNode.Parse("""{"type":"object","properties":{"job":{"type":"integer"}},"required":["job"]}""")!;
    private static JsonObject Definition(string name, string description, JsonNode schema) => new() { ["name"] = name, ["description"] = description, ["inputSchema"] = schema };
    private JsonArray Tools() => new([.. tools.Select(t => Definition(t.Name, t.Description, JsonNode.Parse(t.ParametersJson)!)), .. JobTools.Select(t => t!.DeepClone())]);

    /// <summary>What the relay needs to introduce the app while it is closed.</summary>
    public string Describe() => new JsonObject { ["version"] = version, ["instructions"] = instructions, ["tools"] = new JsonArray([.. tools.Select(t => (JsonNode)Definition(t.Name, t.Description, JsonNode.Parse(t.ParametersJson)!))]) }.ToJsonString(Plain);

    /// <summary>The same list with every call answered by <paramref name="closed"/>. A missing or broken copy (the connection is off) gives an empty list.</summary>
    public static McpServer Offline(string? kept, string closed)
    {
        try
        {
            if (kept is not null && JsonNode.Parse(kept) is JsonObject o)
                return new(McpStdio.Text(o["version"]) ?? "", McpStdio.Text(o["instructions"]) ?? "", [.. o["tools"]!.AsArray().Select(t => new AiTool(McpStdio.Text(t!["name"])!, McpStdio.Text(t["description"]) ?? "",
                    t["inputSchema"]!.ToJsonString(), (_, _) => throw new InvalidOperationException(closed)))], TimeSpan.FromSeconds(1));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NullReferenceException) { }
        return new("", closed, [], TimeSpan.FromSeconds(1));
    }

    /// <summary>One message; null for a notification.</summary>
    public async Task<string?> HandleAsync(string message, CancellationToken ct)
    {
        JsonNode? m; try { m = JsonNode.Parse(message); } catch (JsonException) { return McpStdio.Error(null, -32700, "Parse error"); }
        if (m is not JsonObject o) return McpStdio.Error(null, -32600, "Invalid request");
        if (o["id"] is not { } id) return null;
        var p = o["params"] as JsonObject;
        switch (McpStdio.Text(o["method"]))
        {
            case "initialize":
                return Result(new JsonObject
                {
                    ["protocolVersion"] = McpStdio.Text(p?["protocolVersion"]) is { } want && Versions.Contains(want) ? want : Versions[0], ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                    ["serverInfo"] = new JsonObject { ["name"] = "mazesta-test", ["title"] = "Mazesta Test", ["version"] = version }, ["instructions"] = instructions,
                });
            case "ping": return Result([]);
            case "tools/list": return Result(new JsonObject { ["tools"] = Tools() });
            case "resources/list": return Result(new JsonObject { ["resources"] = new JsonArray() });
            case "prompts/list": return Result(new JsonObject { ["prompts"] = new JsonArray() });
            case "tools/call": break;
            default: return McpStdio.Error(id, -32601, "Method not found");
        }
        string name = McpStdio.Text(p?["name"]) ?? "";
        if (name is "get_job" or "cancel_job")
        {
            if (!(p!["arguments"]?["job"] is JsonValue v && v.TryGetValue(out int n) && _jobs.TryGetValue(n, out var job))) return Answer("""{"error":"no such job"}""", false);
            if (name == "cancel_job") job.Stop.Cancel();
            return await Wait(job).ConfigureAwait(false);
        }
        if (tools.All(t => t.Name != name)) return McpStdio.Error(id, -32602, tools.Count == 0 ? instructions : "Unknown tool: " + name)   /* (switched off: a tool known from before is told why) */;
        onCall?.Invoke(name);
        // The work has its own stop: given a number, it goes on after this call is answered. Until then, a caller that goes away takes it along.
        var stop = new CancellationTokenSource(); string args = p?["arguments"]?.ToJsonString() ?? "{}";
        var started = new Job(Interlocked.Increment(ref _lastJob), name, Task.Run(() => Run(name, args, stop.Token), CancellationToken.None), stop);
        try { return await Wait(started).ConfigureAwait(false); }
        catch (OperationCanceledException) { stop.Cancel(); throw; }

        async Task<string> Wait(Job job)
        {
            if (await Task.WhenAny(job.Work, Task.Delay(patience, ct)).ConfigureAwait(false) == job.Work) { var (result, ok) = await job.Work.ConfigureAwait(false); return Answer(result, ok); }
            ct.ThrowIfCancellationRequested();
            _jobs[job.Id] = job;
            foreach (var old in _jobs.Values.Where(j => j.Work.IsCompleted).OrderByDescending(j => j.Id).Skip(KeptJobs)) _jobs.TryRemove(old.Id, out _);
            return Answer(new JsonObject { ["running"] = true, ["job"] = job.Id, ["tool"] = job.Tool, ["note"] = "not finished: it is still running, or the question on the computer's screen is not answered yet. Call get_job for the result; do not tell a result before." }.ToJsonString(Plain), true);
        }
        string Result(JsonObject r) => new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), ["result"] = r }.ToJsonString(Plain);
        string Answer(string text, bool ok) => Result(new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }), ["isError"] = !ok });
    }

    private async Task<(string, bool)> Run(string name, string args, CancellationToken stop)
    {
        try { return await AiAgent.InvokeAsync(tools, new ToolCall("mcp", name, args), stop).ConfigureAwait(false); }
        catch (OperationCanceledException) { return ("""{"cancelled":true,"note":"stopped before it finished; there is no result"}""", false); }
    }

    /// <summary>Stops what still runs: the app closes, or the connection is switched off.</summary>
    public void StopAll() { foreach (var j in _jobs.Values) j.Stop.Cancel(); }
}
