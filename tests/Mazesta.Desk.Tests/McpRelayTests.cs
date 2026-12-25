using System.Net; using System.Net.Http; using Xunit;
namespace Mazesta.Desk.Tests;

public class McpRelayTests
{
    private sealed class Site(HttpStatusCode code, string body) : HttpMessageHandler
    {
        public string? Asked, Auth;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct) { Asked = m.RequestUri + " " + await m.Content!.ReadAsStringAsync(ct); Auth = m.Headers.Authorization?.ToString(); return new(code) { Content = new StringContent(body) }; }
    }
    private static Task<string?> Ask(Site site, bool signedIn = true) => McpRelay.AskAsync(new HttpClient(site), () => signedIn ? (new Uri("https://shop.example/"), "abc") : null, """{"id":1}""", default);

    [Fact] public async Task A_request_goes_to_the_sites_own_address_with_the_sign_in()
    {
        var site = new Site(HttpStatusCode.OK, """{"jsonrpc":"2.0","id":1,"result":{}}"""); Assert.Contains("result", await Ask(site));
        Assert.Equal("""https://shop.example/wp-json/mazesta/v1/mcp {"id":1}""", site.Asked); Assert.Equal("Bearer abc", site.Auth);
    }
    [Fact] public async Task Without_a_sign_in_or_with_a_page_instead_of_an_answer_it_says_why()
    {
        var none = new Site(HttpStatusCode.OK, ""); Assert.Contains("sign in", (await Assert.ThrowsAsync<InvalidOperationException>(() => Ask(none, false))).Message); Assert.Null(none.Asked);
        Assert.Contains("sign in", (await Assert.ThrowsAsync<InvalidOperationException>(() => Ask(new Site(HttpStatusCode.Unauthorized, "{}")))).Message);
        var page = (await Assert.ThrowsAsync<InvalidOperationException>(() => Ask(new Site(HttpStatusCode.BadGateway, "<html>")))).Message; Assert.Contains("502", page); Assert.DoesNotContain("abc", page);
    }
    [Fact] public void A_missing_or_broken_file_is_nobody_signed_in()
    {
        string f = Path.GetTempFileName(); try { File.WriteAllText(f, """{"server":"https://shop.example","token":""}"""); Assert.Null(McpRelay.Read(f)); File.WriteAllText(f, "{"); Assert.Null(McpRelay.Read(f)); } finally { File.Delete(f); }
        Assert.Null(McpRelay.Read(f));
    }
}
