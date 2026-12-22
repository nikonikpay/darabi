using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Xunit;
namespace Mazesta.Desk.Tests;

/// <summary>How long the pages wait for the copy, at the shop's size and beyond. Runs when MAZESTA_DESK_BENCH names a file to write: "file|times" (1 = 15,000 records, as the live site had).</summary>
public class ReplicaSpeedTests
{
    private static JsonElement J(string s) { using var d = JsonDocument.Parse(s); return d.RootElement.Clone(); }

    [Fact]
    public void Lists_of_a_large_shop()
    {
        if (Environment.GetEnvironmentVariable("MAZESTA_DESK_BENCH")?.Split('|') is not [var log, var times]) return;
        int x = int.Parse(times, System.Globalization.CultureInfo.InvariantCulture); string dir = Path.Combine(Path.GetTempPath(), "mzbench-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        var text = new StringBuilder(); void Line(string s) => text.AppendLine(s);
        try
        {
            string file = Path.Combine(dir, "r.db"); string[] names = ["رضا", "سارا", "علی", "مریم", "حسین", "زهرا", "امیر", "نگار"], fam = ["محمدی", "احمدی", "رضایی", "کریمی", "Smith", "حسینی"];
            string note = string.Join(' ', Enumerable.Repeat("توضیح کار انجام شده روی سیستم", 6));
            string Parts(int i) => "[" + string.Join(',', Enumerable.Range(0, 9).Select(p => $$"""{"kind":"k{{p}}","model":"Part {{p}} {{i % 97}}","serial":"SN{{i}}-{{p}}","months":36,"starts_at":"2026-01-01","ends_at":"2029-01-01"}""")) + "]";
            string Items(int i) => "[" + string.Join(',', Enumerable.Range(0, 6).Select(p => $$"""{"product_id":{{(i + p) % 900 + 1}},"name":"Item {{(i + p) % 900}}","qty":1,"price":12500000,"serials":["X{{i}}{{p}}"]}""")) + "]";
            var kinds = new (string Kind, int N, Func<int, string> Doc)[]
            {
                ("customers", 8200 * x, i => $$"""{"id":{{i}},"name":"{{names[i % 8]}} {{fam[i % 6]}} {{i}}","mobile":"0912{{i:D7}}","mobiles":["0935{{i:D7}}"],"phone":"","group":"{{(i % 5 == 0 ? "vip" : "")}}","roles":["buyer"],"accounts":[],"address":"تهران، خیابان {{i}}","notes":"{{note}}","updated":"2026-01-01 10:00:00"}"""),
                ("jobs", 3300 * x, i => $$"""{"id":{{i}},"service_no":"S{{i}}","customer_id":{{i % 8200 + 1}},"device":"PC {{i % 50}}","device_serial":"D{{i}}","complaint":"{{note}}","work":"{{note}}","status":"{{(i % 3 == 0 ? "queue" : "done")}}","parts":[],"calls":[{"id":{{i}},"at":"2026-01-01 10:00:00","next_at":"","text":"{{note}}"}]}"""),
                ("builds", 2500 * x, i => $$"""{"id":{{i}},"number":"B{{i}}","title":"RTX {{i % 90}}","customer_id":{{i % 8200 + 1}},"status":"{{(i % 4 == 0 ? "testing" : "delivered")}}","parts":{{Parts(i)}},"calls":[],"notes":"{{note}}"}"""),
                ("invoices", 3000 * x, i => $$"""{"id":{{i}},"no":"{{i}}","kind":"{{(i % 9 == 0 ? "proforma" : "sale")}}","status":"{{(i % 9 == 0 ? "draft" : "final")}}","customer_id":{{i % 8200 + 1}},"at":"2026-{{i % 12 + 1:D2}}-{{i % 28 + 1:D2}}","total":75000000,"items":{{Items(i)}}}"""),
                ("payments", 4000 * x, i => $$"""{"id":{{i}},"direction":"in","method":"card","customer_id":{{i % 8200 + 1}},"at":"2026-{{i % 12 + 1:D2}}-{{i % 28 + 1:D2}}","amount":75000000,"confirmed":{{(i % 10 == 0 ? 0 : 1)}},"notes":""}"""),
                ("products", 900 * x, i => $$"""{"id":{{i}},"name":"Item {{i}}","brand":"Asus","sku":"K{{i}}","category":"gpu","stock":{{i % 4}},"price":12500000}"""),
                ("vendors", 60 * x, i => $$"""{"id":{{i}},"customer_id":{{i}},"name":"تأمین {{i}}","kind":"supplier","phone":"","notes":""}"""),
                ("purchases", 800 * x, i => $$"""{"id":{{i}},"vendor_id":{{i % 60 + 1}},"invoice_no":"P{{i}}","bought_at":"2026-{{i % 12 + 1:D2}}-01","items":{{Items(i)}}}"""),
            };
            string all = string.Join(',', kinds.Select(k => $"\"{k.Kind}\""));
            using (var r = new Replica(file))
            {
                r.Own("a", "http://x"); int total = 0; var sw = Stopwatch.StartNew();
                foreach (var k in kinds) foreach (var chunk in Enumerable.Range(1, k.N).Chunk(400)) { r.Apply(J($$"""{"cursor":"c","more":false,"reset":false,"drop":[],"up":{"{{k.Kind}}":[{{string.Join(',', chunk.Select(k.Doc))}}]},"del":{},"kinds":[{{all}}],"seq":7,"epoch":"e","flag":""}""")); total += chunk.Length; }
                Line($"{total:N0} records written in {sw.ElapsedMilliseconds:N0} ms, file {new FileInfo(file).Length / 1048576.0:F1} MB");
            }
            var config = (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse("""{"buildStatuses":{"testing":"","delivered":""},"jobStatuses":{"queue":"","done":""}}""")!;
            string[] paths = ["staff/customers", "staff/customers?q=" + Uri.EscapeDataString("محمدی 81"), "staff/builds", "staff/builds?q=SN2100-3", "staff/jobs?status=queue", "staff/invoices", "staff/invoices?q=X21005", "staff/payments", "staff/products", "staff/products?q=item%2077&per=15", "staff/purchases", "staff/suppliers", "staff/counts", "staff/followups", "staff/find?q=81", "staff/customers/77", "staff/invoices/99"];
            Line($"{"path",-46}{"first",9}{"then",9}   (ms)");
            foreach (var p in paths)
            {
                using var r = new Replica(file);   // first: this list is the first thing opened after the program starts
                var sw = Stopwatch.StartNew(); Assert.NotNull(r.Answer(p, _ => null, () => config)); double first = sw.Elapsed.TotalMilliseconds;
                for (int i = 0; i < 3; i++) r.Answer(p, _ => null, () => config);
                sw.Restart(); for (int i = 0; i < 10; i++) r.Answer(p, _ => null, () => config);
                Line($"{Uri.UnescapeDataString(p),-46}{first,9:F1}{sw.Elapsed.TotalMilliseconds / 10,9:F1}");
            }
            File.WriteAllText(log, text.ToString());
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
