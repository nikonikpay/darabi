using System.Text; using System.Text.Json.Nodes; using Mazesta.Core.Ai; using Mazesta.Diagnostics.Ai; using Xunit;
namespace Mazesta.Diagnostics.Tests;

public class McpServerTests
{
    private const string NoArgs = """{"type":"object","properties":{}}""";
    private static readonly AiTool Sensors = new("get_sensors", "دما", NoArgs, (_, _) => Task.FromResult("""{"cpu":61.5}"""));
    private static McpServer Server(TimeSpan patience, params AiTool[] tools) => new("1.2.3", "how", tools, patience);
    private static async Task<JsonNode> Ask(McpServer s, string method, string p = "{}", CancellationToken ct = default)
        => JsonNode.Parse((await s.HandleAsync($$"""{"jsonrpc":"2.0","id":7,"method":"{{method}}","params":{{p}}}""", ct))!)!;
    private static string Text(JsonNode r) => (string)r["result"]!["content"]![0]!["text"]!;

    [Fact] public async Task It_introduces_itself_lists_the_tools_and_answers_a_call()
    {
        var s = Server(TimeSpan.FromSeconds(5), Sensors);
        var hello = await Ask(s, "initialize", """{"protocolVersion":"2025-06-18"}"""); Assert.Equal("2025-06-18", (string?)hello["result"]!["protocolVersion"]); Assert.Equal(7, (int)hello["id"]!);
        Assert.Equal(["get_sensors", "get_job", "cancel_job"], (await Ask(s, "tools/list"))["result"]!["tools"]!.AsArray().Select(t => (string)t!["name"]!));
        var r = await Ask(s, "tools/call", """{"name":"get_sensors"}"""); Assert.Equal("""{"cpu":61.5}""", Text(r)); Assert.False((bool)r["result"]!["isError"]!);
        Assert.Null(await s.HandleAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""", default));
        Assert.Equal(-32601, (int)(await Ask(s, "nope"))["error"]!["code"]!); Assert.Equal(-32602, (int)(await Ask(s, "tools/call", """{"name":"x"}"""))["error"]!["code"]!);
        Assert.Equal(-32700, (int)JsonNode.Parse((await s.HandleAsync("{", default))!)!["error"]!["code"]!);
    }

    [Fact] public async Task A_long_call_becomes_a_job_whose_result_is_read_later()
    {
        var end = new TaskCompletionSource<string>(); var s = Server(TimeSpan.FromMilliseconds(50), new AiTool("run_tests", "d", NoArgs, (_, _) => end.Task));
        var first = JsonNode.Parse(Text(await Ask(s, "tools/call", """{"name":"run_tests"}""")))!; Assert.True((bool)first["running"]!); int job = (int)first["job"]!;
        Assert.Contains("running", Text(await Ask(s, "tools/call", $$$"""{"name":"get_job","arguments":{"job":{{{job}}}}}""")));
        end.SetResult("""{"passed":1}"""); Assert.Equal("""{"passed":1}""", Text(await Ask(s, "tools/call", $$$"""{"name":"get_job","arguments":{"job":{{{job}}}}}""")));
        Assert.True((bool)(await Ask(s, "tools/call", """{"name":"get_job","arguments":{"job":99}}"""))["result"]!["isError"]!);
    }

    [Fact] public async Task A_cancelled_job_is_never_a_result()
    {
        var s = Server(TimeSpan.FromMilliseconds(50), new AiTool("run_tests", "d", NoArgs, async (_, ct) => { await Task.Delay(-1, ct); return "x"; }));
        int job = (int)JsonNode.Parse(Text(await Ask(s, "tools/call", """{"name":"run_tests"}""")))!["job"]!;
        var r = await Ask(s, "tools/call", $$$"""{"name":"cancel_job","arguments":{"job":{{{job}}}}}"""); if (Text(r).Contains("running")) r = await Ask(s, "tools/call", $$$"""{"name":"get_job","arguments":{"job":{{{job}}}}}""");
        Assert.True((bool)r["result"]!["isError"]!); Assert.Contains("cancelled", Text(r));
    }

    [Fact] public async Task A_caller_that_goes_away_stops_its_work()
    {
        var stopped = new TaskCompletionSource(); using var cts = new CancellationTokenSource(50);
        var s = Server(TimeSpan.FromSeconds(30), new AiTool("run_tests", "d", NoArgs, async (_, ct) => { try { await Task.Delay(-1, ct); } finally { stopped.SetResult(); } return "x"; }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ask(s, "tools/call", """{"name":"run_tests"}""", cts.Token)); await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact] public async Task While_the_app_is_closed_the_kept_copy_lists_the_tools_and_a_call_says_so()
    {
        var off = McpServer.Offline(Server(TimeSpan.FromSeconds(1), Sensors).Describe(), "open Mazesta");
        Assert.Equal(3, (await Ask(off, "tools/list"))["result"]!["tools"]!.AsArray().Count); var r = await Ask(off, "tools/call", """{"name":"get_sensors"}"""); Assert.Contains("open Mazesta", Text(r)); Assert.True((bool)r["result"]!["isError"]!);
        foreach (var broken in new[] { null, "{", "[]", "{}" }) Assert.NotNull((await Ask(McpServer.Offline(broken, "off"), "initialize"))["result"]);
        Assert.Equal("off", (string?)(await Ask(McpServer.Offline(null, "off"), "tools/call", """{"name":"get_sensors"}"""))["error"]!["message"]);
    }

    [Fact] public async Task The_stdio_side_answers_a_line_with_a_line_and_drops_a_cancelled_request()
    {
        string lines = """
            {"id":1,"method":"slow"}
            {"method":"notifications/cancelled","params":{"requestId":1}}
            {"id":"b","method":"quick"}
            not json
            {"id":3,"method":"bad"}
            """;
        using var output = new MemoryStream();
        await McpStdio.RunAsync(new MemoryStream(Encoding.UTF8.GetBytes(lines)), output, async (line, ct) =>
        {
            if (line.Contains("slow")) await Task.Delay(-1, ct);
            return line.Contains("bad") ? throw new InvalidOperationException("why") : "{\"id\":\"b\",\n\"result\":\"سلام\"}";
        });
        var got = Encoding.UTF8.GetString(output.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, got.Length); Assert.Contains("""{"id":"b","result":"سلام"}""", got); Assert.Contains(got, l => l.Contains("-32700")); Assert.Contains(got, l => l.Contains("\"why\"") && l.Contains("\"id\":3")); Assert.DoesNotContain(got, l => l.Contains("\"id\":1,"));
    }
}
