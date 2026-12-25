using System.Net; using System.Net.Http; using System.Net.Http.Headers; using System.Security.Cryptography; using System.Text; using System.Text.Json; using Mazesta.Core.Ai;
namespace Mazesta.Desk;

/// <summary>
/// <c>MazestaDesk.exe --mcp</c>: what an AI program on this computer starts to work with the shop's records. Each request goes as it is to the site's own MCP address with this PC's sign-in, so the site
/// decides what this person may read and write, as for the program itself. It only reads desk.json (the program may be open beside it), asks the site nothing on its own, and never writes the sign-in out.
/// </summary>
internal static class McpRelay
{
    private const string SignIn = "Nobody is signed in to Mazesta Desk on this computer. Ask the user to open Mazesta Desk and sign in, then try again.";

    public static void Run(string dataDir)
    {
        // a redirect is not followed: it would carry the sign-in to wherever it points (as in SiteSession)
        using var http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(60), MaxResponseContentBufferSize = 16 * 1024 * 1024 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MazestaDesk/1");
        string file = Path.Combine(dataDir, "desk.json");
        McpStdio.RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput(), (line, ct) => AskAsync(http, () => Read(file), line, ct)).GetAwaiter().GetResult();
    }

    /// <summary>The site's address and the sign-in as the program last kept them; read for each request, so signing in, out or to another site counts at once.</summary>
    internal static (Uri Server, string Token)? Read(string file)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file)); var r = doc.RootElement;
            return DeskRules.Server(r.GetProperty("server").GetString()) is { } server && r.GetProperty("token").GetString() is { Length: > 0 } token ? (server, SiteSession.Unseal(token)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or CryptographicException or FormatException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    internal static async Task<string?> AskAsync(HttpClient http, Func<(Uri Server, string Token)?> session, string line, CancellationToken ct)
    {
        if (session() is not { } s) throw new InvalidOperationException(SignIn);
        using var ask = new HttpRequestMessage(HttpMethod.Post, new Uri(s.Server, DeskRules.ApiRoot + "mcp")) { Content = new StringContent(line, Encoding.UTF8, "application/json") };
        ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.Token); ask.Headers.Accept.ParseAdd("application/json");
        HttpResponseMessage reply;
        try { reply = await http.SendAsync(ask, ct).ConfigureAwait(false); }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !ct.IsCancellationRequested)) { throw new InvalidOperationException("The site did not answer. A record being saved may or may not have been saved: look before saving it again."); }
        using (reply)
        {
            if (reply.StatusCode == HttpStatusCode.Unauthorized) throw new InvalidOperationException(SignIn);
            string text = await reply.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            try { using var doc = JsonDocument.Parse(text); if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("jsonrpc", out _)) return text; } catch (JsonException) { }
            throw new InvalidOperationException($"The site answered with an error ({(int)reply.StatusCode}).");
        }
    }
}
