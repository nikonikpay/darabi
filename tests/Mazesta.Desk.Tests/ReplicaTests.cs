using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Mazesta.Desk;
namespace Mazesta.Desk.Tests;

/// <summary>The PC's copy: what the site sends is kept sealed and answers the pages' reads; and (with a local WordPress in MAZESTA_DESK_LIVE) it answers them as the site itself does.</summary>
[Collection("live-site")]   // the tests against one real site run one after another: one's changes are the other's surprise
public class ReplicaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mzrep-" + Guid.NewGuid().ToString("N"));
    public ReplicaTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static JsonElement J(string s) { using var d = JsonDocument.Parse(s); return d.RootElement.Clone(); }
    private static string Sync(string up, bool reset = false, string drop = "[]", string del = "{}", bool more = false) =>
        $$"""{"cursor":"c1","more":{{(more ? "true" : "false")}},"reset":{{(reset ? "true" : "false")}},"drop":{{drop}},"up":{{up}},"del":{{del}},"kinds":["customers","products","builds"],"seq":7,"head":7,"epoch":"e","flag":""}""";

    [Fact]
    public void What_the_site_sends_answers_the_lists_sealed_on_disk_and_ready_only_when_whole()
    {
        string file = Path.Combine(_dir, "r.db");
        using (var r = new Replica(file))
        {
            r.Own("ali", "http://x");
            r.Apply(J(Sync("""{"customers":[{"id":1,"name":"رضا محمدی","mobile":"09120000001"},{"id":2,"name":"سارا","mobile":"09120000002"}]}""", reset: true, more: true)));
            Assert.False(r.Ready);
            r.Apply(J(Sync("""{"builds":[{"id":5,"title":"RTX 4070","status":"queue","customer_id":1,"parts":[{},{}]}],"products":[{"id":3,"name":"B cpu","stock":0},{"id":4,"name":"A ssd","stock":2}]}""")));
            Assert.True(r.Ready && r.OwnedBy("ali", "http://x"));
            var all = r.Answer("staff/customers", _ => null, () => null)!.Value; Assert.Equal(2, all.GetProperty("total").GetInt32()); Assert.Equal(2, all.GetProperty("items")[0].GetProperty("id").GetInt32());
            Assert.Equal(1, all.GetProperty("items")[1].GetProperty("builds").GetInt32());
            // Persian digits and the customer's name find the computer; the name shown is the customer's as it is now
            var found = r.Answer("staff/builds?q=" + Uri.EscapeDataString("محمدی ۴۰۷۰"), _ => null, () => null)!.Value; Assert.Equal(1, found.GetProperty("total").GetInt32());
            Assert.Equal("رضا محمدی", found.GetProperty("items")[0].GetProperty("customer_name").GetString()); Assert.Equal(2, found.GetProperty("items")[0].GetProperty("parts_count").GetInt32());
            Assert.Equal(4, r.Answer("staff/products", _ => null, () => null)!.Value.GetProperty("items")[0].GetProperty("id").GetInt32());
            Assert.Equal(1, r.Answer("staff/products?instock=1", _ => null, () => null)!.Value.GetProperty("total").GetInt32());
            Assert.Equal(1, r.Answer("staff/customers/1", _ => null, () => null)!.Value.GetProperty("builds").GetArrayLength());
            Assert.Null(r.Answer("staff/invoices", _ => null, () => null));     // a kind this person does not hold is the site's to answer (or refuse)
            Assert.Null(r.Answer("staff/stats", _ => null, () => null)); Assert.Null(r.Answer("staff/customers/99", _ => null, () => null));
            r.Written("staff/builds/status", J("""{"id":5,"status":"testing"}""")); var one = r.Answer("staff/builds/5", _ => null, () => null)!.Value; Assert.Equal("testing", one.GetProperty("status").GetString()); Assert.Equal("RTX 4070", one.GetProperty("title").GetString());
            r.Apply(J(Sync("{}", del: """{"customers":[2]}""", drop: """["products"]"""))); Assert.Equal(1, r.Count("customers")); Assert.Equal(0, r.Count("products"));
        }
        Assert.DoesNotContain("0912", System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(file)));
        using var again = new Replica(file); Assert.True(again.Ready); Assert.Equal(1, again.Answer("staff/customers", _ => null, () => null)!.Value.GetProperty("total").GetInt32());
        again.Own("sara", "http://x"); Assert.False(again.Ready); Assert.Equal(0, again.Count("customers"));   // another person: nothing of the first's
    }

    [Fact]
    public void Money_paid_into_someones_account_is_found_by_their_name_as_it_is_now()
    {
        using var r = new Replica(Path.Combine(_dir, "via.db")); r.Own("ali", "http://x");
        r.Apply(J(Sync("""{"customers":[{"id":1,"name":"شهاب"}],"vendors":[{"id":8,"customer_id":0,"name":"ماتریکس","kind":"warranty"}],"payments":[{"id":5,"direction":"in","customer_id":1,"via_id":8,"via_name":"old","at":"2026-01-01"},{"id":6,"direction":"in","customer_id":1,"via_id":0,"at":"2026-01-01"}]}""", reset: true).Replace("""["customers","products","builds"]""", """["customers","vendors","payments"]""")));
        var a = r.Answer("staff/payments?q=" + Uri.EscapeDataString("ماتریکس"), _ => [], () => null)!.Value.GetProperty("items");
        Assert.Equal(1, a.GetArrayLength()); Assert.Equal((5, "ماتریکس"), (a[0].GetProperty("id").GetInt32(), a[0].GetProperty("via_name").GetString()));
    }

    [Fact]
    public void A_filter_is_kept_to_or_the_question_is_the_sites()
    {
        using var r = new Replica(Path.Combine(_dir, "f.db")); r.Own("ali", "http://x");
        const string kinds = """["customers","vendors","purchases","payments","shortages"]""";
        string All(string vendor) => Sync($$"""{"customers":[{"id":1,"name":"a","roles":["customer"],"accounts":[]},{"id":2,"name":"b","roles":["customer","seller"],"accounts":[{"no":"77"}]}],"vendors":[{{vendor}},{"id":9,"customer_id":0,"name":"z","kind":"warranty"}],"payments":[{"id":1,"direction":"in","confirmed":0,"at":"2026-01-01"},{"id":2,"direction":"in","confirmed":1,"at":"2026-01-01"},{"id":3,"direction":"out","confirmed":0,"at":"2026-01-01"}],"shortages":[{"id":1,"status":"open"},{"id":2,"status":"looking"},{"id":3,"status":"bought"},{"id":4,"status":"arrived"}]}""", reset: true).Replace("""["customers","products","builds"]""", kinds);
        r.Apply(J(All("""{"id":8,"name":"b","kind":"supplier"}""")));
        int[]? Ids(string path) => r.Answer(path, _ => [], () => null) is { } a ? [.. a.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetInt32())] : null;
        Assert.Equal([2], Ids("staff/customers?role=seller")!); Assert.Equal([2, 1], Ids("staff/customers?role=")!); Assert.Null(Ids("staff/customers?never_heard_of=1"));
        Assert.Equal([1], Ids("staff/payments?confirmed=0")!); Assert.Equal([2], Ids("staff/payments?confirmed=1")!); Assert.Null(Ids("staff/cheques?due=soon"));
        Assert.Equal([1, 2], Ids("staff/shortages?status=pending")!); Assert.Equal([1, 2, 3], Ids("staff/shortages?status=active")!);
        Assert.Null(Ids("staff/suppliers"));   // a plugin that does not say whose record a supplier is
        r.Apply(J(All("""{"id":8,"customer_id":2,"name":"b","kind":"supplier"}""")));
        Assert.Equal([8, 9], Ids("staff/suppliers")!); Assert.Equal([8], Ids("staff/suppliers?role=seller")!); Assert.Empty(Ids("staff/suppliers?role=payee")!);
        Assert.Equal("77", r.Answer("staff/suppliers", _ => null, () => null)!.Value.GetProperty("items")[0].GetProperty("accounts")[0].GetProperty("no").GetString());
    }

    [Fact]
    public void Only_a_real_change_counts_as_one()
    {
        using var r = new Replica(Path.Combine(_dir, "v.db")); r.Own("ali", "http://x"); r.Apply(J(Sync("""{"customers":[{"id":1,"name":"a","n":1}]}""")));
        r.Preload(default); int was = r.Revision;
        Assert.False(r.Apply(J(Sync("""{"customers":[{"n":1,"id":1,"name":"a"}]}"""))).Changed); Assert.Equal(was, r.Revision);   // the last seconds' changes are sent twice
        Assert.True(r.Apply(J(Sync("""{"customers":[{"id":1,"name":"b","n":1}]}"""))).Changed); Assert.NotEqual(was, r.Revision);
        Assert.False(r.Apply(J(Sync("{}", del: """{"customers":[5]}"""))).Changed); Assert.True(r.Apply(J(Sync("{}", del: """{"customers":[1]}"""))).Changed);
    }

    [Fact]
    public void An_account_is_worked_out_here_with_what_waits_and_never_guessed_unasked()
    {
        using var r = new Replica(Path.Combine(_dir, "acc.db")); r.Own("ali", "http://x");
        r.Apply(J(Sync("""{"customers":[{"id":1,"name":"ماتریکس"}],"invoices":[{"id":7,"kind":"sale","kindText":"فاکتور فروش","status":"final","no":"24","customer_id":1,"at":"2026-12-01","total":1000,"paid":0,"remaining":1000,"items":[]}]}""", reset: true)
            .Replace("""["customers","products","builds"]""", """["customers","vendors","invoices","payments","cheques","jobs","purchases"]""")));
        var config = JsonNode.Parse("""{"acc":{"kinds":{"sale":"فاکتور فروش"},"methods":{"card":"کارت"},"chequeStatuses":{}},"me":{"perms":{"accounting":2,"payments":2}}}""")!.AsObject(); const string path = "staff/customers/1/account";
        var queue = new[] { new QueuedCall("a", "staff/payments", """{"id":0,"direction":"in","amount":"400","method":"card","customer_id":1,"at":"2026-12-02"}""", DateTime.Now, Temp: 8_000_000_000_000_001) };
        Assert.Null(r.Answer(path, _ => null, () => config, queue));   // debts by hand are not in this copy and the site has not told them: not given as if it were whole
        var acc = r.Answer(path, _ => null, () => config, queue, guess: true)!.Value; Assert.Equal(600, acc.GetProperty("balance").GetInt64()); Assert.Equal("", acc.GetProperty("dues_at").GetString());
        Assert.True(acc.GetProperty("ledger")[1].GetProperty("pending").GetBoolean());
        acc = r.Answer(path, _ => null, () => config, [queue[0] with { Error = "نه" }], guess: true)!.Value; Assert.Equal(1000, acc.GetProperty("balance").GetInt64()); Assert.True(acc.GetProperty("ledger")[1].GetProperty("refused").GetBoolean());   // refused: shown, counts for nothing
        config["me"]!["perms"]!["accounting"] = 0; Assert.Null(r.Answer(path, _ => null, () => config, queue, guess: true));
    }

    [Fact]
    public async Task The_copy_of_a_real_site_answers_as_the_site_does_and_follows_it()
    {
        string[] cfg = (Environment.GetEnvironmentVariable("MAZESTA_DESK_LIVE") ?? "").Split('|');
        if (cfg.Length != 5) return;   // no local site given
        var ct = CancellationToken.None; var log = new List<string>(); var wrong = new List<string>();
        string dirA = Path.Combine(_dir, "a"), dirB = Path.Combine(_dir, "b"); Directory.CreateDirectory(dirA); Directory.CreateDirectory(dirB);
        using var proxy = new LiveSyncTests.Proxy(cfg[0]); using var a = new SiteSession(dirA); using var b = new SiteSession(dirB);
        Assert.True(a.SetServer(proxy.Url)); Assert.True(b.SetServer(cfg[0]));
        Assert.Equal(200, (await a.LoginAsync(cfg[1], cfg[2], ct)).Status); Assert.Equal(200, (await b.LoginAsync(cfg[3], cfg[4], ct)).Status);
        var watch = Stopwatch.StartNew(); Assert.True(await a.SyncAsync(ct), a.State.Error); log.Add($"first copy: {a.State.Received} records in {watch.ElapsedMilliseconds} ms");
        Assert.True(a.State.Ready);
        await a.CallAsync("GET", "staff/config", null, ct); await a.CallAsync("GET", "staff/shortages?per=1", null, ct);   // what the lists hold beside their rows

        var paths = new List<string> { "staff/customers", "staff/customers?page=2&per=5", "staff/customers?q=" + Uri.EscapeDataString("مشتری"), "staff/products", "staff/products?instock=1", "staff/products?q=" + Uri.EscapeDataString("کالا"),
            "staff/builds", "staff/builds?status=queue", "staff/jobs", "staff/jobs?status=received", "staff/invoices", "staff/invoices?kind=sale&status=final", "staff/invoices?kind=template&per=50", "staff/invoices?kind=proforma",
            "staff/payments", "staff/payments?direction=in", "staff/cheques", "staff/ships", "staff/ships?status=open", "staff/shortages", "staff/shortages?status=active", "staff/purchases", "staff/suppliers", "staff/suppliers?role=seller", "staff/suppliers?role=payee", "staff/customers?role=seller", "staff/customers?role=customer", "staff/payments?confirmed=0", "staff/payments?confirmed=1", "staff/shortages?status=pending", "staff/counts", "staff/followups", "staff/invoices?kind=proforma&status=draft&per=50",
            "staff/tasks?box=mine&per=50", "staff/tasks?box=sent&per=50", "staff/tasks?box=review", "staff/tasks?box=done&per=50", "staff/tasks?box=all&per=50", "staff/flows" };
        foreach (var kind in new[] { "customers", "builds", "jobs", "invoices", "purchases", "tasks" })
        {
            var l = await b.CallAsync("GET", "staff/" + kind + "?per=3", null, ct);
            if (l.Status == 200) paths.AddRange(l.Data!.Value.GetProperty("items").EnumerateArray().Select(x => "staff/" + kind + "/" + x.GetProperty("id").GetRawText()));
        }
        var goods = await b.CallAsync("GET", "staff/products?per=2", null, ct);
        foreach (var x in goods.Data!.Value.GetProperty("items").EnumerateArray())
        {
            string id0 = x.GetProperty("id").GetRawText(); var lite = await a.CallAsync("GET", "staff/products/" + id0 + "?lite=1", null, ct); Assert.True(lite.Data!.Value.GetProperty("lite").GetBoolean());
            Same("product " + id0, "", JsonNode.Parse((await b.CallAsync("GET", "staff/products/" + id0, null, ct)).Data!.Value.GetProperty("product").GetRawText()), JsonNode.Parse(lite.Data!.Value.GetProperty("product").GetRawText()), wrong);
        }
        // every person's and every supplier's account, line for line; a plugin before 2.32 keeps the debts written by hand to itself: A has asked for those once
        var people = new List<string>();
        for (int page = 1; ; page++)
        {
            var l = await b.CallAsync("GET", "staff/customers?per=50&page=" + page, null, ct); var ids = l.Data!.Value.GetProperty("items").EnumerateArray().Select(x => "staff/customers/" + x.GetProperty("id").GetRawText() + "/account").ToList();
            people.AddRange(ids); if (ids.Count < 50) break;
        }
        int asked = proxy.Served; foreach (var path in people) await a.CallAsync("GET", path, null, ct); log.Add($"{people.Count} accounts opened with {proxy.Served - asked} requests");
        people.AddRange((await b.CallAsync("GET", "staff/suppliers", null, ct)).Data!.Value.GetProperty("items").EnumerateArray().Select(x => "staff/suppliers/" + x.GetProperty("id").GetRawText() + "/account"));
        paths.AddRange(people); var lines = new Dictionary<string, int>();
        proxy.Up = false;   // from here A has no site: every answer is its own copy
        long slowest = 0;
        foreach (var path in paths)
        {
            var theirs = await b.CallAsync("GET", path, null, ct);
            watch.Restart(); var mine = await a.CallAsync("GET", path, null, ct); slowest = Math.Max(slowest, watch.ElapsedMilliseconds);
            if (theirs.Status != 200) continue;
            if (mine.Status != 200) { wrong.Add($"{path}: copy answered {mine.Status} {mine.Error}"); continue; }
            Same(path, "", JsonNode.Parse(theirs.Data!.Value.GetRawText()), JsonNode.Parse(mine.Data!.Value.GetRawText()), wrong);
            if (theirs.Data!.Value.TryGetProperty("ledger", out var led)) foreach (var r in led.EnumerateArray()) { string what = r.GetProperty("kind").GetString() + (r.TryGetProperty("dead", out var dead) && dead.GetBoolean() ? " dead" : "") + (r.TryGetProperty("via", out _) ? " via" : ""); lines[what] = lines.GetValueOrDefault(what) + 1; }
        }
        log.Add("account lines compared: " + string.Join(", ", lines.Select(l => l.Key + " " + l.Value)));
        log.Add($"{paths.Count} reads answered with the site cut off, slowest {slowest} ms");

        proxy.Up = true;
        string mobile = "0937" + Random.Shared.Next(1000000, 9999999);
        var made = await a.CallAsync("POST", "staff/customers", JsonSerializer.Serialize(new { name = "مشتری نسخهٔ محلی", mobile, notes = new string('ی', 3000) }), ct); Assert.Equal(200, made.Status);   // (large: goes gzipped)
        long id = made.Data!.Value.GetProperty("id").GetInt64();
        var seen = await a.CallAsync("GET", "staff/customers?q=" + mobile, null, ct); Assert.Equal(1, seen.Data!.Value.GetProperty("total").GetInt32());
        var onSite = await b.CallAsync("GET", "staff/customers/" + id, null, ct); Assert.Equal(3000, onSite.Data!.Value.GetProperty("customer").GetProperty("notes").GetString()!.Length);

        // another desk changes it: the minute's check (the static file) brings it
        string stamp = onSite.Data!.Value.GetProperty("customer").GetProperty("updated").GetString()!;
        await Task.Delay(1100);
        Assert.Equal(200, (await b.CallAsync("POST", "staff/customers", JsonSerializer.Serialize(new { id, updated = stamp, name = "نام تازه از کامپیوتر دیگر", mobile }), ct)).Status);
        await a.TickAsync(ct);
        var after = await a.CallAsync("GET", "staff/customers/" + id, null, ct); Assert.Equal("نام تازه از کامپیوتر دیگر", after.Data!.Value.GetProperty("customer").GetProperty("name").GetString());

        // taken for editing while the copy is behind: the site says so and the copy is brought up to date
        stamp = after.Data!.Value.GetProperty("customer").GetProperty("updated").GetString()!; await Task.Delay(1100);
        Assert.Equal(200, (await b.CallAsync("POST", "staff/customers", JsonSerializer.Serialize(new { id, updated = stamp, name = "نام سوم", mobile }), ct)).Status);
        var locked = await a.CallAsync("POST", "staff/lock", JsonSerializer.Serialize(new { entity = "customer", id }), ct); Assert.Equal(200, locked.Status); Assert.True(locked.Data!.Value.TryGetProperty("stale", out _), locked.Data!.Value.GetRawText());
        Assert.Equal("نام سوم", (await a.CallAsync("GET", "staff/customers/" + id, null, ct)).Data!.Value.GetProperty("customer").GetProperty("name").GetString());
        await a.CallAsync("POST", "staff/lock", JsonSerializer.Serialize(new { entity = "customer", id, release = true }), ct);

        if (Environment.GetEnvironmentVariable("MAZESTA_DESK_LOG") is { Length: > 0 } file) File.WriteAllLines(file, log.Concat(wrong));
        Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(40)));
    }

    /// <summary>Money entered with the site cut off stands in the accounts at once, and the site's own account, after everything is sent, is the same one.</summary>
    [Fact]
    public async Task Money_entered_without_the_site_is_in_the_account_as_the_site_will_have_it()
    {
        string[] cfg = (Environment.GetEnvironmentVariable("MAZESTA_DESK_LIVE") ?? "").Split('|');
        if (cfg.Length != 5) return;   // no local site given
        var ct = CancellationToken.None; string dirA = Path.Combine(_dir, "ma"), dirB = Path.Combine(_dir, "mb"); Directory.CreateDirectory(dirA); Directory.CreateDirectory(dirB);
        using var proxy = new LiveSyncTests.Proxy(cfg[0]); using var a = new SiteSession(dirA); using var b = new SiteSession(dirB); a.SetServer(proxy.Url); b.SetServer(cfg[0]);
        Assert.Equal(200, (await a.LoginAsync(cfg[1], cfg[2], ct)).Status); Assert.Equal(200, (await b.LoginAsync(cfg[3], cfg[4], ct)).Status);
        async Task<JsonObject> Post(SiteSession s, string path, object body) { var r = await s.CallAsync("POST", path, JsonSerializer.Serialize(body), ct); Assert.True(r.Status is 200 or 201 or 202, $"{path}: {r.Status} {r.Error}"); return JsonNode.Parse(r.Data!.Value.GetRawText())!.AsObject(); }
        async Task<JsonObject> Get(SiteSession s, string path) { var r = await s.CallAsync("GET", path, null, ct); Assert.True(r.Status == 200, $"{path}: {r.Status} {r.Error}"); return JsonNode.Parse(r.Data!.Value.GetRawText())!.AsObject(); }
        int n = Random.Shared.Next(1000000, 9999999); long Id(JsonObject o) => (long)o["id"]!; string today = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        long who = Id(await Post(b, "staff/customers", new { name = "حساب بی‌سایت " + n, mobile = "0914" + n, roles = new[] { "customer" } })), holder = Id(await Post(b, "staff/customers", new { name = "نگهدار " + n, mobile = "0915" + n, roles = new[] { "seller", "payee" } }));
        long vendor = (long)(await Get(b, "staff/suppliers"))["items"]!.AsArray().Single(v => (long)v!["customer_id"]! == holder)!["id"]!;
        async Task<long> Sale(long price, long discount) { long id = Id(await Post(b, "staff/invoices", new { kind = "sale", customer_id = who, title = "سیستم", discount, items = new[] { new { name = "کالای " + price, qty = 2, unit_price = price } } })); await Post(b, "staff/invoices/finalize", new { id }); return id; }
        long sold = await Sale(1_000_000, 150_000), gone = await Sale(70_000, 0);
        await Post(b, "staff/payments", new { direction = "in", amount = 70_000, method = "cash", customer_id = who, invoice_id = gone, at = "2026-12-20" }); await Post(b, "staff/invoices/void", new { id = gone, reason = "آزمایش" });
        var cheque = await Post(b, "staff/payments", new { direction = "in", amount = 90_000, method = "cheque", customer_id = who, at = "2026-12-21", cheque = new { no = "B" + n, due_at = "2027-01-05" } }); await Post(b, "staff/cheques", new { id = (long)cheque["cheque"]!["id"]!, status = "bounced" });
        await Post(b, "staff/dues", new { customer_id = who, side = "debit", amount = 40_000, at = "2026-12-01", text = "ماندهٔ قدیم" }); await Post(b, "staff/dues", new { customer_id = who, side = "credit", amount = 5_000, at = "2026-12-02", text = "طلب" });
        long job = Id(await Post(b, "staff/jobs", new { customer_id = who, device = "لپ‌تاپ", status = "received", received_at = "2026-12-10", labor_price = 200_000, complaint = "روشن نمی‌شود" }));

        Assert.True(await a.SyncAsync(ct), a.State.Error); await a.CallAsync("GET", "staff/config", null, ct); await a.CallAsync("GET", "staff/me", null, ct);
        string mine = $"staff/customers/{who}/account", other = $"staff/customers/{holder}/account", side = $"staff/suppliers/{vendor}/account"; var start = await Get(a, mine);
        string stamp = (string)(await Get(a, "staff/jobs/" + job))["updated"]!; await Task.Delay(1100);
        proxy.Up = false;
        await Post(a, "staff/payments", new { direction = "in", amount = "2,000,000", method = "card", account = "ملت", invoice_id = sold, customer_id = who, tx = "111", at = today });
        Assert.Equal((long)start["balance"]! - 2_000_000, (long)(await Get(a, mine))["balance"]!);   // at once
        await Post(a, "staff/payments", new { direction = "in", amount = 300_000, method = "transfer", customer_id = who, via_id = vendor, via_account = "6037", tx = "222", at = today, confirmed = 0 });
        await Post(a, "staff/payments", new { direction = "out", amount = 10_000, method = "cash", customer_id = who, at = today });
        await Post(a, "staff/payments", new { direction = "out", amount = 25_000, method = "cash", vendor_id = vendor, at = today });
        await Post(a, "staff/payments", new { direction = "in", amount = 60_000, method = "cheque", customer_id = who, at = today, cheque = new { no = "Q" + n, due_at = "2027-02-01" } });
        await Post(a, "staff/invoices", new { kind = "sale", customer_id = who, title = "نیمه‌کاره", at = today, items = new[] { new { name = "رم", qty = 1, unit_price = 33_000 } } });
        await Post(a, "staff/jobs", new { id = job, updated = stamp, status = "ready", labor_price = "250000", discount = "20000", pays = new object[] { new { amount = 100_000, account = "ملت", tx = "333", holder = "", via_id = 0, paid_at = today }, new { amount = "50000", account = "", tx = "444", holder = "", via_id = vendor, paid_at = today } } });
        await Post(a, "staff/jobs", new { customer_id = who, device = "کیس", status = "received", received_at = today, labor_price = 80_000, parts = new[] { new { name = "فن", qty = 2, unit_price = 15_000 } } });
        var here = new[] { await Get(a, mine), await Get(a, other), await Get(a, side) };
        Assert.Contains(here[0]["ledger"]!.AsArray(), r => (string?)r!["ref"] == "due"); Assert.Equal(8, here[0]["ledger"]!.AsArray().Count(r => r!["pending"] is not null && (string)r["kind"]! is not "job"));
        if (Environment.GetEnvironmentVariable("MAZESTA_DESK_LOG") is { Length: > 0 } file) File.WriteAllText(file + ".json", here[0].ToJsonString(new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));

        proxy.Up = true; await a.FlushAsync(ct); Assert.Equal(0, a.Queue.Pending); Assert.True(await a.SyncAsync(ct));
        // a debt written by hand is in the account the page draws right after it, and out of it once taken away
        long owed = (long)(await Get(a, mine))["balance"]!; long due = Id(await Post(a, "staff/dues", new { customer_id = who, side = "debit", amount = 7_000, at = today, text = "کار دیگر" })); Assert.Equal(owed + 7_000, (long)(await Get(a, mine))["balance"]!);
        await Post(a, "staff/dues/delete", new { id = due }); Assert.Equal(owed, (long)(await Get(a, mine))["balance"]!);
        // the numbers the site gives (a service's, an invoice's) are the only difference
        static string Plain(JsonNode? r) => string.Join(" | ", new[] { "at", "kind", "ref", "text", "debit", "credit", "dead", "type", "how", "tx", "balance", "left", "settled", "what" }.Select(k => System.Text.RegularExpressions.Regex.Replace(r![k]?.ToString().Replace("false", "") ?? "", @"سرویس \S+", "سرویس")));
        int i = 0;
        foreach (var path in new[] { mine, other, side })
        {
            var site = await Get(b, path); var was = here[i++]; var now = await Get(a, path);
            foreach (var x in new[] { was, now })
            {
                var differ = site["ledger"]!.AsArray().Select(Plain).Zip(x["ledger"]!.AsArray().Select(Plain)).Where(p => p.First != p.Second).ToList();
                Assert.True(differ.Count == 0 && site["ledger"]!.AsArray().Count == x["ledger"]!.AsArray().Count, path + "\n" + string.Join("\n", differ.Select(p => "site " + p.First + "\nhere " + p.Second)));
                Assert.Equal((long)site["balance"]!, (long)x["balance"]!);
                foreach (var s in new[] { "owes", "owed" }) if (site["open"] is { } open) Assert.Equal(open[s]!.AsArray().Select(Plain), x["open"]![s]!.AsArray().Select(Plain));
            }
        }
    }

    /// <summary>Everything the site answered is in the copy's answer with the same value; rows in the same order. (The copy may hold more about a row than the site's list gives.)</summary>
    private static void Same(string path, string at, JsonNode? site, JsonNode? copy, List<string> wrong)
    {
        switch (site)
        {
            case JsonObject o:
                if (copy is not JsonObject c) { wrong.Add($"{path}{at}: not an object"); return; }
                foreach (var (k, v) in o) if (k != "photos") Same(path, at + "." + k, v, c[k], wrong);
                break;
            case JsonArray a:
                if (copy is not JsonArray b || b.Count != a.Count) { wrong.Add($"{path}{at}: {a.Count} on the site, {(copy as JsonArray)?.Count} in the copy"); return; }
                for (int i = 0; i < a.Count; i++) Same(path, $"{at}[{i}]", a[i], b[i], wrong);
                break;
            default:
                string x = site?.ToJsonString() ?? "null", y = copy?.ToJsonString() ?? "null";
                if (x != y && !(site is not null && copy is not null && site.ToString() == copy.ToString())) wrong.Add($"{path}{at}: site {x} copy {y}");
                break;
        }
    }
}
