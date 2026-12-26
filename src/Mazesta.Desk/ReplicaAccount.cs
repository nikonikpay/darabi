using System.Globalization;
using System.Text.Json.Nodes;
namespace Mazesta.Desk;

/// <summary>A person's or supplier's account worked out on this PC, from the copy and what waits in the queue: the plugin's MZC_Acc::ledger, vendor_ledger, party_ledger and open_items line for line
/// (the live comparison in ReplicaTests holds the two together), so money entered without the site is in the account at once.</summary>
internal sealed partial class Replica
{
    private static readonly string[] AccountKinds = ["customers", "vendors", "invoices", "payments", "cheques", "jobs"];
    private static string Toman(long n) => n.ToString("N0", CultureInfo.InvariantCulture) + " تومان";
    private static string Off(long off, long gross) { off = Math.Min(off, gross); return off > 0 ? $" — با تخفیف {Toman(off)} (قبل از تخفیف {Toman(gross)})" : ""; }
    private static string Tail(string s, string before = " — ") => s.Length > 0 ? before + s : "";
    private static string Today() => DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>One line of an account. A line the site refused is shown and counts for nothing.</summary>
    private static JsonObject Line(JsonObject of, string at, string kind, string ref_, long id, string key, string text, long debit, long credit, string type, string how = "", string tx = "", bool dead = false)
    {
        bool refused = IsTrue(of, "refused"); if (refused) (debit, credit, dead, text) = (0, 0, true, text + " — سایت نپذیرفت، حساب نمی‌شود");
        var o = new JsonObject { ["at"] = at, ["kind"] = kind, ["ref"] = ref_, ["id"] = id, ["key"] = key, ["text"] = text, ["debit"] = debit, ["credit"] = credit, ["dead"] = dead, ["type"] = type, ["how"] = how, ["tx"] = tx, ["at_j"] = Jalali(at) };
        if (IsTrue(of, "pending")) o["pending"] = true; if (refused) o["refused"] = true;
        return o;
    }

    private static List<JsonObject> ByDay(IEnumerable<JsonObject> rows) => rows.OrderBy(r => Str(r, "at"), StringComparer.Ordinal).ToList();
    private List<JsonObject> All(string kind, Func<JsonObject, bool> want) => View(kind).Values.Select(r => r.Doc).Where(want).OrderBy(d => Num(d, "id")).ToList();
    private string Name(string kind, long id) => id > 0 && View(kind).TryGetValue(id, out var r) ? Str(r.Doc, "name") : "";

    /// <summary>The payments written on services: the service, the payment, whose account it went to, and its day.</summary>
    private IEnumerable<(JsonObject Job, JsonObject Pay, string At)> JobPays(Func<JsonObject, JsonObject, bool> want) =>
        All("jobs", j => j["pays"] is JsonArray { Count: > 0 }).SelectMany(j => ((JsonArray)j["pays"]!).OfType<JsonObject>().Where(p => Num(p, "amount") > 0 && want(j, p))
            .Select(p => (j, p, At: Str(p, "paid_at") is { Length: > 0 } day ? day : Str(j, "received_at") is { Length: > 0 } came ? came : Str(j, "created")))).OrderBy(x => x.At, StringComparer.Ordinal);

    /// <summary>The answer of staff/customers/{id}/account or staff/suppliers/{id}/account; null when this person's rights or this copy do not hold all of it. The debts and credits entered by hand
    /// are in the copy from plugin 2.32 on; before it they are taken from <paramref name="kept"/>, the site's last answer, and with none the account is given only when <paramref name="guess"/> says so,
    /// marked with the day they are known to ("dues_at", empty: not known).</summary>
    private JsonObject? Account(string who, long id, JsonObject? config, JsonObject? kept, bool guess)
    {
        bool person = who == "customers";
        if (config?["acc"] is not JsonObject acc || acc["kinds"] is not JsonObject kinds || acc["methods"] is not JsonObject methods || acc["chequeStatuses"] is not JsonObject states) return null;
        if (config["me"]?["perms"] is not JsonObject perms || Num(perms, "accounting") < 1 || Num(perms, "payments") < 1 || !AccountKinds.All(Holds) || !View(who == "customers" ? who : "vendors").TryGetValue(id, out var self)) return null;
        List<long> sides = person ? All("vendors", v => Num(v, "customer_id") == id).Select(v => Num(v, "id")).ToList() : [id];
        var bought = sides.Count == 0 ? [] : Holds("purchases") ? All("purchases", p => sides.Contains(Num(p, "vendor_id"))) : null;
        // buy prices or service prices this person may not see: the sums would be wrong
        if (bought is null || bought.Any(p => p["items"] is not JsonArray l || l.OfType<JsonObject>().Any(i => !i.ContainsKey("unit_cost"))) || View("jobs").Values.Any(r => !r.Doc.ContainsKey("labor_price") && !IsTrue(r.Doc, "pending"))) return null;
        bool byHand = !person || Holds("dues") || OfflineQueue.TempsIn("[" + id + "]").Count > 0;   // (nobody wrote a debt by hand for someone the site does not know yet)
        if (!byHand && kept is null && !guess) return null;

        string Method(JsonObject p) => Str(methods, Str(p, "method")) is { Length: > 0 } m ? m : Str(p, "method");
        (string No, bool Dead, string Word) Cheque(JsonObject p)
        {
            if (p["cheque"] is not JsonObject q) return ("", false, "");
            var now = Num(q, "id") is > 0 and var n && View("cheques").TryGetValue(n, out var c) ? c.Doc : q; bool dead = Str(now, "status") is "bounced" or "cancelled";
            return (Str(now, "no"), dead, dead ? $" — {Str(states, Str(now, "status"))}، حساب نمی‌شود" : "");
        }
        bool OfSide(JsonObject p) => sides.Contains(Num(p, "vendor_id"));

        IEnumerable<JsonObject> OfVendor(long vid)
        {
            foreach (var u in bought!.Where(u => Num(u, "vendor_id") == vid))
                yield return Line(u, Str(u, "bought_at"), "purchase", "purchase", Num(u, "id"), "", "فاکتور خرید " + (Str(u, "invoice_no") is { Length: > 0 } no ? no : "#" + Num(u, "id")), ((JsonArray)u["items"]!).OfType<JsonObject>().Sum(i => Num(i, "qty") * Num(i, "unit_cost")), 0, "خرید");
            foreach (var p in All("payments", p => Num(p, "vendor_id") == vid && Num(p, "via_id") == 0))
            {
                var (no, dead, word) = Cheque(p); bool out_ = Str(p, "direction") == "out"; long sum = dead ? 0 : Num(p, "amount");
                yield return Line(p, Str(p, "at"), "pay", "payment", Num(p, "id"), "", (out_ ? "پرداخت " : "دریافت از فروشنده ") + Method(p) + Tail(no, " ") + word, out_ ? 0 : sum, out_ ? sum : 0, out_ ? "پرداخت ما" : "دریافت از فروشنده", Method(p) + Tail(Str(p, "account")), Str(p, "tx"), dead);
            }
            // money a customer paid to this party instead of to us: it settles what we owe them
            foreach (var p in All("payments", p => Num(p, "via_id") == vid))
            {
                string from = Name("customers", Num(p, "customer_id")), to = Str(p, "via_account");
                var o = Line(p, Str(p, "at"), "pay", "payment", Num(p, "id"), "", $"دریافت از مشتری «{from}» به جای ما — {Method(p)}" + Tail(to, " — به حساب ") + (Num(p, "confirmed") != 0 ? "" : " (تأییدنشده)"), 0, Num(p, "amount"), "مشتری به حساب ایشان واریز کرد", $"{Method(p)}{Tail(to)} — مشتری: {from}", Str(p, "tx"));
                o["via"] = true; yield return o;
            }
            foreach (var (j, p, at) in JobPays((_, p) => Num(p, "via_id") == vid))
            {
                string from = Name("customers", Num(j, "customer_id")), no = JobNo(j);
                var o = Line(j, at, "job_pay", "job", Num(j, "id"), "", $"دریافت از مشتری «{from}» به جای ما — سرویس {no}", 0, Num(p, "amount"), "مشتری به حساب ایشان واریز کرد", $"سرویس {no} — مشتری: {from}", Str(p, "tx"));
                o["via"] = true; yield return o;
            }
        }

        List<JsonObject> rows = [];
        if (!person) rows.AddRange(ByDay(OfVendor(id)));
        else
        {
            foreach (var v in All("invoices", v => Num(v, "customer_id") == id && Str(v, "status") == "final" && Str(v, "kind") is "sale" or "return"))
            {
                bool sale = Str(v, "kind") == "sale"; long total = Num(v, "total");
                rows.Add(Line(v, Str(v, "at"), Str(v, "kind"), "invoice", Num(v, "id"), "invoice:" + Num(v, "id"), $"{Str(kinds, Str(v, "kind"))} {Str(v, "no")}{Off(Num(v, "discount"), Num(v, "subtotal"))}", sale ? total : 0, sale ? 0 : total, sale ? "فروش" : "برگشت از فروش"));
            }
            foreach (var v in All("invoices", v => Num(v, "customer_id") == id && Str(v, "status") == "draft" && Str(v, "kind") == "sale" && Num(v, "total") > 0))
                rows.Add(Line(v, Str(v, "at") is { Length: > 0 } at ? at : Today(), "sale_open", "invoice", Num(v, "id"), "invoice:" + Num(v, "id"), $"{Str(kinds, "sale")} پیش‌نویس — هنوز قطعی نشده؛ مبلغ تا الان {Toman(Num(v, "total"))}، فعلاً حساب نمی‌شود", 0, 0, "فروش (پیش‌نویس)", dead: true));
            foreach (var j in All("jobs", j => Num(j, "customer_id") == id))
            {
                // the site books a service as finished by its state; an old one's own flag comes with the record from plugin 2.32 on
                bool waits = IsTrue(j, "pending"), done = j.ContainsKey("service_done") && !waits ? Num(j, "service_done") != 0 : Str(j, "status") is "ready" or "delivered";
                if (!done && Str(j, "status") == "cancelled") continue;
                long gross = Num(j, "labor_price") + (j["parts"] is JsonArray used ? used.OfType<JsonObject>().Sum(p => Math.Max(1, Num(p, "qty")) * Num(p, "unit_price")) : 0), total = Math.Max(0, gross - Num(j, "discount")); if (!done && total == 0) continue;
                string at = Str(j, "closed_at") is { Length: > 0 } closed ? closed : waits && Str(j, "status") == "delivered" ? Today() : Str(j, "received_at") is { Length: > 0 } came ? came : Str(j, "created");
                rows.Add(Line(j, at, done ? "job" : "job_open", "job", Num(j, "id"), "job:" + Num(j, "id"), "سرویس " + JobNo(j) + (done ? Off(Num(j, "discount"), gross) : $" — هنوز تمام نشده؛ هزینهٔ تا الان {Toman(total)}، فعلاً حساب نمی‌شود"), done ? total : 0, 0, "سرویس", dead: !done));
            }
            foreach (var (j, p, at) in JobPays((j, _) => Num(j, "customer_id") == id))
            {
                string via = Name("vendors", Num(p, "via_id")), to = via.Length > 0 ? $"به حساب «{via}»" : Str(p, "account");
                rows.Add(Line(j, at, "job_pay", "job", Num(j, "id"), "job:" + Num(j, "id"), "پرداخت سرویس " + JobNo(j) + Tail(to), 0, Num(p, "amount"), via.Length > 0 ? "دریافت به حساب دیگران" : "دریافت (سرویس)", to.Length > 0 ? to : Str(p, "holder"), Str(p, "tx")));
            }
            foreach (var p in All("payments", p => Num(p, "customer_id") == id))
            {
                var (no, dead, word) = Cheque(p); bool in_ = Str(p, "direction") == "in"; long sum = dead ? 0 : Num(p, "amount"), inv = Num(p, "invoice_id"); string via = Name("vendors", Num(p, "via_id")), to = via.Length > 0 ? $" — به حساب «{via}»" : "";
                var v = inv > 0 && View("invoices").TryGetValue(inv, out var held) ? held.Doc : null; string vno = v is null ? Str(p, "invoice_no") : Str(v, "no");
                string for_ = vno.Length == 0 ? "" : $" ({(v is not null && Str(v, "kind") == "return" ? "برگشت از فروش " : "فاکتور ")}{vno}{(v is not null && Str(v, "status") == "void" ? "، باطل شده" : "")})";
                rows.Add(Line(p, Str(p, "at"), "pay", "payment", Num(p, "id"), inv > 0 ? "invoice:" + inv : "", (in_ ? "دریافت " : "پرداخت به مشتری ") + Method(p) + Tail(no, " ") + to + for_ + word, in_ ? 0 : sum, in_ ? sum : 0,
                    in_ ? via.Length > 0 ? "دریافت به حساب دیگران" : "دریافت" : "پرداخت به مشتری", Method(p) + Tail(Str(p, "account")) + to, Str(p, "tx"), dead));
            }
            if (Holds("dues"))
                foreach (var d in All("dues", d => Num(d, "customer_id") == id))
                {
                    bool owes = Str(d, "side") == "debit"; long sum = Num(d, "amount");
                    rows.Add(Line(d, Str(d, "at"), "due", "due", Num(d, "id"), "", Str(d, "text"), owes ? sum : 0, owes ? 0 : sum, owes ? "بدهی ثبت‌شده" : "طلب مشتری"));
                }
            else if (kept?["ledger"] is JsonArray had) rows.AddRange(had.OfType<JsonObject>().Where(r => Str(r, "ref") == "due").OrderBy(r => Num(r, "id")).Select(r => (JsonObject)r.DeepClone()));
            rows = ByDay(rows);
            foreach (long vid in sides)
                foreach (var r in ByDay(OfVendor(vid))) { long owed = Num(r, "debit"); r["debit"] = Num(r, "credit"); r["credit"] = owed; r["vendor_id"] = vid; rows.Add(r); }   // the two sides are written the opposite way round
            rows = ByDay(rows);
        }
        long balance = 0; foreach (var r in rows) { balance += Num(r, "debit") - Num(r, "credit"); r["balance"] = balance; }

        static JsonArray Array(IEnumerable<JsonObject> l) => new(l.Select(x => (JsonNode)x).ToArray());
        IEnumerable<JsonObject> Paid(Func<JsonObject, bool> want) => All("payments", want).OrderByDescending(p => Str(p, "direction") == "in" && Num(p, "confirmed") == 0).ThenByDescending(p => Str(p, "at"), StringComparer.Ordinal).ThenByDescending(p => Num(p, "id")).Take(200).Select(Named);
        IEnumerable<JsonObject> Cheques(Func<JsonObject, bool> want) => All("cheques", want).OrderByDescending(q => Str(q, "status") == "pending").ThenBy(q => Str(q, "due_at"), StringComparer.Ordinal).ThenByDescending(q => Num(q, "id")).Take(100).Select(q =>
        {
            var o = Named(q); if (DateTime.TryParseExact(Str(o, "due_at"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var due)) o["days"] = (int)(due - DateTime.Today).TotalDays; return o;   // (the copy's is of the day it came)
        });
        if (!person) return new JsonObject { ["vendor_id"] = id, ["balance"] = balance, ["ledger"] = Array(rows), ["payments"] = Array(Paid(OfSide)), ["cheques"] = Array(Cheques(OfSide)) };

        var via_ = rows.Where(r => IsTrue(r, "via")).ToList();
        var got = via_.Count == 0 ? [] : Paid(p => sides.Contains(Num(p, "via_id"))).Concat(JobPays((_, p) => sides.Contains(Num(p, "via_id"))).Select(x => new JsonObject
        {
            ["id"] = 0, ["job_id"] = Num(x.Job, "id"), ["job_no"] = Str(x.Job, "service_no"), ["direction"] = "in", ["amount"] = Num(x.Pay, "amount"), ["method"] = "service", ["methodText"] = "سرویس " + JobNo(x.Job), ["account"] = Str(x.Pay, "account"), ["at"] = x.At, ["at_j"] = Jalali(x.At),
            ["customer_id"] = Num(x.Job, "customer_id"), ["customer_name"] = Name("customers", Num(x.Job, "customer_id")), ["via_id"] = Num(x.Pay, "via_id"), ["via_name"] = Name("vendors", Num(x.Pay, "via_id")), ["via_account"] = "", ["confirmed"] = 1, ["tx"] = Str(x.Pay, "tx"), ["notes"] = "", ["cheque"] = null, ["pending"] = IsTrue(x.Job, "pending"),
        })).OrderByDescending(p => Str(p, "at"), StringComparer.Ordinal).Take(200).ToList();
        var invoices = All("invoices", v => Num(v, "customer_id") == id && Str(v, "kind") != "template").OrderByDescending(v => Str(v, "at"), StringComparer.Ordinal).ThenByDescending(v => Num(v, "id")).Take(200).Select(v =>
        {
            var o = Named(v); long now = Num(o, "waiting_paid"); if (now != 0) { o["paid"] = Num(o, "paid") + now; o["remaining"] = Num(o, "remaining") - now; } return o;   // what waits is in the account above it too
        });
        var a = new JsonObject
        {
            ["customer_id"] = id, ["balance"] = balance, ["open"] = Open(rows), ["ledger"] = Array(rows), ["invoices"] = Array(invoices), ["payments"] = Array(Paid(p => Num(p, "customer_id") == id || OfSide(p))), ["cheques"] = Array(Cheques(q => Num(q, "customer_id") == id || OfSide(q))),
            ["site"] = (self.Doc["site"] ?? kept?["site"])?.DeepClone(), ["received"] = new JsonObject { ["count"] = via_.Count, ["total"] = via_.Sum(r => Num(r, "debit")), ["items"] = Array(got) },
        };
        if (!byHand && (kept is null || kept.ContainsKey("offline"))) a["dues_at"] = kept is null ? "" : Str(kept, "offlineAt");
        return a;
    }

    private static string JobNo(JsonObject j) => Str(j, "service_no") is { Length: > 0 } no ? no : IsTrue(j, "pending") ? "تازه" : "";

    /// <summary>What is still open in an account (MZC_Acc::open_items): each sale, return and service less only what was paid on it; the money tied to no document is set off among itself, oldest first.</summary>
    private JsonObject Open(List<JsonObject> rows)
    {
        var docs = new Dictionary<string, JsonObject>(); foreach (var r in rows) if (Str(r, "kind") is "sale" or "return" or "job") docs[Str(r, "key")] = r;
        var net = new List<(JsonObject Doc, long Left)>(); var at = new Dictionary<string, int>(); var free = new List<(JsonObject Row, long Left)>();
        foreach (var r in rows)
        {
            long v = Num(r, "debit") - Num(r, "credit"); string key = Str(r, "key");
            if (docs.TryGetValue(key, out var doc)) { if (at.TryGetValue(key, out int i)) net[i] = (doc, net[i].Left + v); else { at[key] = net.Count; net.Add((doc, v)); } continue; }   // a payment on a draft or void invoice counts as tied to none
            while (v != 0 && free.Count > 0 && free[0].Left > 0 != v > 0)
            {
                long take = Math.Min(Math.Abs(v), Math.Abs(free[0].Left)) * Math.Sign(v); v -= take; free[0] = (free[0].Row, free[0].Left + take);
                if (free[0].Left == 0) free.RemoveAt(0);
            }
            if (v != 0) free.Add((r, v));
        }
        List<JsonObject> owes = [], owed = [];
        void Add(JsonObject r, long left, long amount, string text)
        {
            string at_ = Str(r, "at"); long abs = Math.Abs(left);
            var x = new JsonObject { ["at"] = at_, ["ref"] = Str(r, "ref"), ["id"] = Num(r, "id"), ["text"] = text, ["amount"] = amount, ["settled"] = amount - abs, ["left"] = abs, ["what"] = What(r), ["at_j"] = Jalali(at_) };
            if (IsTrue(r, "pending")) x["pending"] = true; (left > 0 ? owes : owed).Add(x);
        }
        foreach (var (d, left) in net)
        {
            if (left == 0) continue; bool back = Str(d, "kind") == "return"; long abs = Math.Abs(left);
            if (left < 0 == back) Add(d, left, Math.Max(Num(d, "debit") + Num(d, "credit"), abs), Str(d, "text")); else Add(d, left, abs, (back ? "اضافه‌پرداخت — " : "اضافه‌دریافت — ") + Str(d, "text"));
        }
        foreach (var (r, left) in free) Add(r, left, Num(r, "debit") + Num(r, "credit"), Str(r, "text"));
        return new JsonObject { ["owes"] = new JsonArray(ByDay(owes).ToArray<JsonNode>()), ["owed"] = new JsonArray(ByDay(owed).ToArray<JsonNode>()), ["owes_total"] = owes.Sum(x => Num(x, "left")), ["owed_total"] = owed.Sum(x => Num(x, "left")) };
    }

    /// <summary>What an open item is about: the invoice's title and first goods, or the device and what was done to it.</summary>
    private string What(JsonObject r)
    {
        string[] parts = [];
        if (Str(r, "ref") == "invoice" && View("invoices").TryGetValue(Num(r, "id"), out var v))
        {
            var names = v.Doc["items"] is JsonArray l ? l.OfType<JsonObject>().Select(i => Str(i, "name")).ToList() : [];
            parts = [Str(v.Doc, "title"), string.Join("، ", names.Take(3)) + (names.Count > 3 ? $" و {names.Count - 3} قلم دیگر" : "")];
        }
        else if (Str(r, "ref") == "job" && View("jobs").TryGetValue(Num(r, "id"), out var j)) parts = [Str(j.Doc, "device"), Str(j.Doc, "work_done") is { Length: > 0 } done ? done : Str(j.Doc, "complaint")];
        string what = string.Join(" — ", parts.Where(x => x.Length > 0)).Trim(); return what.Length > 200 ? what[..200] : what;
    }
}
