using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;
using Mazesta.Desk;
namespace Mazesta.Desk.Tests;

/// <summary>Records made without the site: seen and used at once, then booked once each with their real numbers. The site here is a small one on this PC that keeps records, answers staff/sync and
/// knows a repeated operation id, as the plugin does; it can be down, lose its answer after booking, or refuse.</summary>
public class OfflineRecordsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mzrec-" + Guid.NewGuid().ToString("N"));
    private readonly FakeSite _web = new(); private SiteSession _site;
    private static readonly CancellationToken None = CancellationToken.None;

    public OfflineRecordsTests() { Directory.CreateDirectory(_dir); _site = new SiteSession(_dir); Assert.True(_site.SetServer(_web.Url)); }

    public void Dispose()
    {
        _site.Dispose(); _web.Dispose(); try { Directory.Delete(_dir, true); } catch (IOException) { }
        // whatever a test did: a number only this PC knows never reached the site
        Assert.DoesNotContain(_web.Seen, x => Regex.IsMatch(x, @"(?<!\d)[89]\d{15}(?!\d)"));
    }

    private sealed class FakeSite : IDisposable
    {
        private readonly HttpListener _http = new(); private readonly Dictionary<string, long> _ops = []; private long _next = 100, _seq = 1;
        public readonly Dictionary<string, Dictionary<long, JsonObject>> Kept = []; public readonly List<string> Seen = [];
        public volatile bool Down, LoseAnswers; public Func<string, JsonObject, string?>? Refuse; public Action<string>? Before;
        public string Url { get; }

        public FakeSite()
        {
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
            Url = $"http://127.0.0.1:{port}"; _http.Prefixes.Add(Url + "/"); _http.Start(); foreach (var k in Kinds) Kept[k] = [];
            _ = Task.Run(async () => { while (true) { HttpListenerContext c; try { c = await _http.GetContextAsync(); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; } Answer(c); } });
        }

        private static readonly string[] Kinds = ["customers", "products", "builds", "jobs", "invoices", "payments", "ships", "shortages", "tasks", "flows"];
        public long Put(string kind, string json) { var o = (JsonObject)JsonNode.Parse(json)!; long id = _next++; o["id"] = id; o["updated"] = "u" + _seq++; Kept[kind][id] = o; return id; }

        private void Answer(HttpListenerContext c)
        {
            string path = c.Request.Url!.AbsolutePath.Split("/mazesta/v1/")[^1], sent = "";
            using (var r = new StreamReader(c.Request.HasEntityBody ? c.Request.InputStream : Stream.Null, Encoding.UTF8))
            {
                if (c.Request.Headers["X-MZC-Gzip"] == "1") { using var g = new StreamReader(new System.IO.Compression.GZipStream(r.BaseStream, System.IO.Compression.CompressionMode.Decompress), Encoding.UTF8); sent = g.ReadToEnd(); }
                else sent = r.ReadToEnd();
            }
            if (Down) { Reply(c, 502, "<html>down</html>"); return; }
            Seen.Add(c.Request.HttpMethod + " " + c.Request.Url.PathAndQuery + " " + sent);
            var (status, text) = Work(c, path, sent);
            if (LoseAnswers && c.Request.HttpMethod == "POST") { Reply(c, 502, "<html>lost</html>"); return; }
            Reply(c, status, text);
        }

        private (int, string) Work(HttpListenerContext c, string path, string sent)
        {
            if (path == "staff/login") return (200, "{\"token\":\"" + new string('a', 64) + "\",\"name\":\"x\"}");
            if (path == "staff/me") return (200, """{"id":7,"name":"علی","roles":[{"key":"assembler","label":"اسمبل"}]}""");
            if (path == "staff/config") return (200, """{"jobStatuses":{"received":"پذیرش شد"},"groups":{"customer":"مشتری"},"acc":{"kinds":{"sale":"فاکتور فروش"},"statuses":{"draft":"پیش‌نویس"},"methods":{"cash":"نقد"}}}""");
            if (path == "staff/sync")
            {
                var up = new JsonObject(); foreach (var (k, all) in Kept) up[k] = new JsonArray(all.Values.Select(x => (JsonNode)x.DeepClone()).ToArray());
                return (200, new JsonObject { ["cursor"] = "c", ["more"] = false, ["reset"] = false, ["drop"] = new JsonArray(), ["up"] = up, ["del"] = new JsonObject(), ["kinds"] = new JsonArray(Kinds.Select(k => (JsonNode)k).ToArray()), ["seq"] = _seq, ["head"] = _seq, ["epoch"] = "e", ["flag"] = "" }.ToJsonString());
            }
            string kind = path.Split('/')[^1]; if (c.Request.HttpMethod != "POST" || !Kept.TryGetValue(kind, out var rows)) return (404, "{\"error\":\"?\"}");
            var body = (JsonObject)JsonNode.Parse(sent)!; string op = c.Request.Headers["X-MZC-Op"] ?? ""; long id = long.TryParse(body["id"]?.ToString(), out long n) ? n : 0;
            Before?.Invoke(kind);
            if (id == 0 && op != "" && _ops.TryGetValue(op, out long had)) { var again = (JsonObject)rows[had].DeepClone(); again["duplicate"] = true; return (200, again.ToJsonString()); }
            if (Refuse?.Invoke(kind, body) is { } no) return (422, new JsonObject { ["error"] = no }.ToJsonString());
            if (id == 0) { body.Remove("id"); id = Put(kind, body.ToJsonString()); _ops[op] = id; if (kind == "jobs") rows[id]["service_no"] = "S-" + id; }
            else { foreach (var (k, v) in body) if (k is not ("id" or "offline_at")) rows[id][k] = v?.DeepClone(); rows[id]["updated"] = "u" + _seq++; }
            return (200, rows[id].ToJsonString());
        }

        private static void Reply(HttpListenerContext c, int status, string text)
        {
            byte[] b = Encoding.UTF8.GetBytes(text); c.Response.StatusCode = status; c.Response.ContentType = text[0] == '<' ? "text/html" : "application/json";
            try { c.Response.OutputStream.Write(b); c.Response.Close(); } catch (HttpListenerException) { }
        }

        public void Dispose() => _http.Close();
    }

    private async Task In(string user = "ali") { Assert.Equal(200, (await _site.LoginAsync(user, "p", None)).Status); Assert.True(await _site.SyncAsync(None)); await _site.CallAsync("GET", "staff/config", null, None); }
    private async Task<JsonElement> Post(string path, string body, int want = 202) { var r = await _site.CallAsync("POST", path, body, None); Assert.True(want == r.Status, r.Status + " " + r.Error); return r.Data ?? default; }
    private async Task<JsonElement> Get(string path) { var r = await _site.CallAsync("GET", path, null, None); Assert.True(r.Status == 200, path + " " + r.Status + " " + r.Error); return r.Data!.Value; }
    private static long Id(JsonElement e) => e.GetProperty("id").GetInt64();
    private static string S(JsonElement e, params string[] at) { foreach (var a in at) e = e.GetProperty(a); return e.ToString(); }

    [Fact]
    public async Task A_customer_a_job_and_a_payment_made_without_the_site_are_seen_at_once_and_go_with_their_real_numbers_after_a_restart()
    {
        await In(); _web.Down = true;
        long c = Id(await Post("staff/customers", """{"id":0,"name":"نیما تهرانی","mobiles":["09121112233"],"group":"customer"}"""));
        var job = await Post("staff/jobs", $$"""{"id":0,"device":"لپ‌تاپ","status":"received","customer_id":{{c}},"received_at":"2026-12-23","labor_price":"500000","discount":"0","parts":[]}"""); long j = Id(job);
        Assert.Equal("پذیرش شد", S(job, "statusText")); Assert.Equal("1405/10/02", S(job, "received_at_j")); Assert.Equal("نیما تهرانی", S(job, "customer_name")); Assert.Equal("500000", S(job, "total"));
        long inv = Id(await Post("staff/invoices", $$"""{"id":0,"kind":"sale","customer_id":{{c}},"at":"2026-12-23","discount":"1000","tax_pct":"10","items":[{"name":"CPU","qty":2,"unit_price":5500}]}"""));
        await Post("staff/payments", $$"""{"id":0,"direction":"in","amount":"4000","method":"cash","customer_id":{{c}},"invoice_id":{{inv}},"at":"2026-12-23"}""");
        // the search, the lists and the pages show them
        Assert.Equal(1, (await Get("staff/customers?q=" + Uri.EscapeDataString("تهرانی 1112"))).GetProperty("total").GetInt32());
        Assert.Equal(1, (await Get("staff/customers/" + c)).GetProperty("jobs").GetArrayLength()); Assert.Equal("true", S(await Get("staff/jobs/" + j), "pending").ToLowerInvariant());
        var draft = await Get("staff/invoices/" + inv); Assert.Equal("11000", S(draft, "total")); Assert.Equal("4000", S(draft, "waiting_paid"));
        Assert.Equal(422, (await _site.CallAsync("POST", "staff/invoices/finalize", $$"""{"id":{{inv}}}""", None)).Status); Assert.Equal(200, (await _site.CallAsync("POST", "staff/lock", $$"""{"entity":"job","id":{{j}}}""", None)).Status);
        // the program is closed and opened again before the line is back
        _site.Dispose(); _site = new SiteSession(_dir); Assert.Equal(1, (await Get("staff/jobs")).GetProperty("total").GetInt32());
        _web.Down = false; Assert.Equal((4, 0, false), await _site.FlushAsync(None));
        var (cid, _) = Assert.Single(_web.Kept["customers"]); var pay = Assert.Single(_web.Kept["payments"]).Value; var (iid, i) = Assert.Single(_web.Kept["invoices"]);
        Assert.Equal(cid.ToString(), Assert.Single(_web.Kept["jobs"]).Value["customer_id"]!.ToString()); Assert.Equal(cid.ToString(), i["customer_id"]!.ToString()); Assert.Equal((cid + "", iid + ""), (pay["customer_id"]!.ToString(), pay["invoice_id"]!.ToString()));
        // a page still open on the first number gets the real record, and there is one of each
        Assert.Equal(cid.ToString(), S(await Get("staff/customers/" + c), "customer", "id")); Assert.Equal(1, (await Get("staff/jobs")).GetProperty("total").GetInt32()); Assert.Equal(0, _site.Queue.Pending);
        await Post("staff/jobs", $$"""{"id":{{j}},"notes":"بعد"}""", 200); Assert.Equal("بعد", Assert.Single(_web.Kept["jobs"]).Value["notes"]!.ToString());
    }

    [Fact]
    public async Task A_task_and_a_workflow_started_without_the_site_are_in_the_lists_and_on_their_record_and_are_made_once()
    {
        long flow = _web.Put("flows", """{"name":"ساخت سیستم","kind":"job","active":true,"steps":[{"title":"اسمبل","users":[],"roles":["assembler"],"all":false},{"title":"کنترل","users":[9],"roles":[],"all":false}]}""");
        await In(); await Get("staff/me"); _web.Down = true;
        long j = Id(await Post("staff/jobs", """{"id":0,"device":"لپ‌تاپ","status":"received","received_at":"2026-12-23","parts":[]}"""));
        var run = await Post("staff/tasks", $$"""{"flow_id":{{flow}},"ref_kind":"job","ref_id":{{j}}}""");
        Assert.Equal(("ساخت سیستم", "علی", "True"), (S(run, "title"), S(run, "who"), S(run, "mine"))); Assert.Equal(2, run.GetProperty("steps").GetArrayLength()); Assert.Equal("سرویس — لپ‌تاپ", S(run, "ref_label"));
        long own = Id(await Post("staff/tasks", """{"title":"زنگ به مشتری","body":"","due_at":"2026-12-24","priority":true,"confirm":false,"steps":[{"title":"زنگ","users":[9],"roles":[]}]}"""));
        async Task<int> Box(string q) => (await Get("staff/tasks?" + q)).GetProperty("total").GetInt32();
        Assert.Equal((1, 2, 0, 1), (await Box("box=mine"), await Box("box=sent"), await Box("box=done"), await Box($"ref_kind=job&ref_id={j}")));   // the second is another person's turn
        Assert.Equal(own, Id((await Get("staff/tasks?box=all")).GetProperty("items")[0])); Assert.Equal("1405/10/03", S(await Get("staff/tasks/" + own), "due_at_j"));   // the urgent one first
        Assert.Equal("زنگ دوباره", S(await Post("staff/tasks", $$"""{"id":{{own}},"title":"زنگ دوباره"}"""), "title"));
        await Post("staff/tasks/act", $$"""{"task":{{own}},"action":"done","step":0}""", 422); Assert.Equal(3, _site.Queue.Pending);   // nothing is done on a task the site has not made
        _web.Down = false; Assert.Equal((3, 0, false), await _site.FlushAsync(None));
        _web.Down = true; Assert.NotEqual(202, (await _site.CallAsync("POST", "staff/tasks", $$"""{"id":{{own}},"title":"دیر"}""", None)).Status); Assert.Equal(0, _site.Queue.Pending); _web.Down = false;   // booked now: changed at the site only
        Assert.Equal(2, _web.Kept["tasks"].Count); Assert.Equal(Assert.Single(_web.Kept["jobs"]).Key.ToString(), _web.Kept["tasks"].Values.Single(t => t["flow_id"] is not null)["ref_id"]!.ToString());
        Assert.Equal("زنگ دوباره", _web.Kept["tasks"].Values.Single(t => t["flow_id"] is null)["title"]!.ToString()); Assert.Equal(2, await Box("box=all"));
    }

    [Fact]
    public async Task A_record_booked_by_a_try_whose_answer_was_lost_stays_one_and_keeps_the_change_made_after_it()
    {
        await In(); _web.LoseAnswers = true;
        long c = Id(await Post("staff/customers", """{"id":0,"name":"قبل","mobiles":["09120000009"]}""")); Assert.Single(_web.Kept["customers"]);
        Assert.Equal("بعد", S(await Post("staff/customers", $$"""{"id":{{c}},"name":"بعد"}"""), "name")); Assert.Equal(1, _site.Queue.Pending);
        _web.LoseAnswers = false; var f = await _site.FlushAsync(None); Assert.False(f.Stopped);
        Assert.Equal("بعد", Assert.Single(_web.Kept["customers"]).Value["name"]!.ToString()); Assert.Equal(0, _site.Queue.Pending);
    }

    [Fact]
    public async Task A_task_booked_by_a_try_whose_answer_was_lost_stays_one_and_keeps_the_change_made_after_it()
    {
        await In(); _web.LoseAnswers = true;
        long t = Id(await Post("staff/tasks", """{"title":"قبل","steps":[{"title":"زنگ","users":[7],"roles":[]}]}""")); Assert.Single(_web.Kept["tasks"]);
        await Post("staff/tasks", $$"""{"id":{{t}},"title":"بعد"}"""); _web.LoseAnswers = false; Assert.False((await _site.FlushAsync(None)).Stopped);
        Assert.Equal("بعد", Assert.Single(_web.Kept["tasks"]).Value["title"]!.ToString()); Assert.Equal(0, _site.Queue.Pending); Assert.Empty(_site.Queue.Refused);
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task A_change_made_while_the_new_record_is_on_its_way_is_not_lost(bool refused)
    {
        await In(); _web.Down = true; long c = Id(await Post("staff/customers", """{"id":0,"name":"قبل"}""")); _web.Down = false; int n = 0;
        _web.Before = _ => { if (n++ == 0) Post("staff/customers", $$"""{"id":{{c}},"name":"بعد"}""").Wait(); };
        _web.Refuse = (_, b) => refused && b["name"]!.ToString() == "قبل" ? "نام درست نیست" : null;
        await _site.FlushAsync(None);
        Assert.Equal("بعد", Assert.Single(_web.Kept["customers"]).Value["name"]!.ToString()); Assert.Equal(0, _site.Queue.Pending); Assert.Empty(_site.Queue.Refused);
    }

    [Fact]
    public async Task What_hangs_on_a_refused_record_waits_for_its_correction_and_is_shown_as_refused_when_it_is_dropped()
    {
        await In(); _web.Down = true; _web.Refuse = (k, b) => k == "customers" && b["name"]!.ToString() == "بد" ? "نام درست نیست" : null;
        long a = Id(await Post("staff/customers", """{"id":0,"name":"بد"}""")); await Post("staff/jobs", $$"""{"id":0,"device":"الف","customer_id":{{a}}}""");
        _web.Down = false; Assert.Equal((0, 1, false), await _site.FlushAsync(None)); Assert.Equal(1, _site.Queue.Pending); Assert.Empty(_web.Kept["jobs"]);
        Assert.Equal("بد", S(await Get("staff/customers/" + a), "customer", "name"));   // still here to be corrected
        await Post("staff/customers", $$"""{"id":{{a}},"name":"خوب"}"""); Assert.Equal((2, 0, false), await _site.FlushAsync(None));
        Assert.Equal(Assert.Single(_web.Kept["customers"]).Key.ToString(), Assert.Single(_web.Kept["jobs"]).Value["customer_id"]!.ToString());
        // the same, but the refused one is dropped
        _web.Down = true; long b = Id(await Post("staff/customers", """{"id":0,"name":"بد"}""")); await Post("staff/jobs", $$"""{"id":0,"device":"ب","customer_id":{{b}}}""");
        _web.Down = false; await _site.FlushAsync(None); _site.Queue.Discard(Assert.Single(_site.Queue.Refused).Id);
        Assert.Contains("دیگر در صف نیست", Assert.Single(_site.Queue.Refused).Error); await _site.FlushAsync(None); Assert.Single(_web.Kept["jobs"]);
        Assert.Equal(422, (await _site.CallAsync("POST", "staff/calls", $$"""{"kind":"customer","record":{{b}}}""", None)).Status);
    }

    [Fact]
    public async Task A_change_of_a_record_of_the_site_shows_in_the_list_and_the_answer_and_another_person_sees_none_of_what_waits()
    {
        long p = _web.Put("products", """{"name":"SSD","sell_price":null,"stock":1}"""); await In(); _web.Down = true;
        Assert.Equal("900", S(await Post("staff/products", $$"""{"id":{{p}},"sell_price":900}"""), "sell_price")); var row = (await Get("staff/products")).GetProperty("items")[0]; Assert.Equal("900", S(row, "sell_price"));
        await Post("staff/customers", """{"id":0,"name":"تازه"}"""); Assert.Equal(1, (await Get("staff/customers")).GetProperty("total").GetInt32());
        _web.Down = false; await In("sara"); Assert.Equal(0, (await Get("staff/customers")).GetProperty("total").GetInt32()); Assert.Equal("", S((await Get("staff/products")).GetProperty("items")[0], "sell_price"));
        await _site.FlushAsync(None); Assert.Empty(_web.Kept["customers"]);
        await In(); Assert.Equal(1, (await Get("staff/customers")).GetProperty("total").GetInt32()); await _site.FlushAsync(None); Assert.Single(_web.Kept["customers"]); Assert.Equal("900", _web.Kept["products"][p]["sell_price"]!.ToString());
    }
}
