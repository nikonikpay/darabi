using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace Mazesta.Desk;

/// <summary>What was saved here and has not reached the site yet, laid over the copy while a page is answered: a record made offline is in the lists, the searches and its own page, and a change is
/// seen where the record is. None of it is written into the copy, which holds the site's own word only.</summary>
internal sealed partial class Replica
{
    // set for the length of one answer (under the lock)
    private IReadOnlyList<QueuedCall> _waiting = []; private Dictionary<string, Dictionary<long, Row>> _views = []; private JsonObject? _texts;

    /// <summary>A record of each kind as the site sends an empty one: what a page may read is there.</summary>
    private static readonly Dictionary<string, string> Blank = new()
    {
        ["customers"] = """{"name":"","mobile":"","mobile2":"","mobiles":[],"phone":"","national_id":"","email":"","address":"","notes":"","roles":["customer"],"accounts":[],"group":"customer","groupText":""}""",
        ["products"] = """{"name":"","category":"","categoryText":"","brand":"","sku":"","sell_price":null,"warranty_months":null,"notes":"","stock":0,"wc_id":0,"warranty_type":"","shop_on":0,"shop_price":null,"shop_sale_price":null}""",
        ["builds"] = """{"number":"","service_no":"","invoice_no":"","title":"","device_type":"","deviceText":"","status":"queue","statusText":"","customer_id":0,"customer_name":"","customer_mobile":"","sold_at":"","sold_at_j":"","report_id":"","notes":"","media":[],"software":[],"software_note":"","software_by_customer":"","checks":{"recv":[],"check":[],"note":""},"parts":[],"parts_count":0,"photos":0,"calls":[]}""",
        ["jobs"] = """{"number":"","service_no":"","device":"","device_serial":"","device_type":"","deviceText":"","status":"received","statusText":"","customer_id":0,"customer_name":"","customer_mobile":"","received_at":"","received_at_j":"","closed_at":"","due_at":"","due_at_j":"","invoice_no":"","report_id":"","report_pre":"","complaint":"","diagnosis":"","work_done":"","notes":"","is_mazesta":false,"has_warranty":false,"photos":0,"media":[],"software":[],"software_note":"","software_by_customer":"","checks":{"recv":[],"check":[],"note":""},"parts":[],"recv":[],"calls":[]}""",
        ["invoices"] = """{"kind":"sale","kindText":"","no":null,"status":"draft","statusText":"","customer_id":0,"customer_name":"","customer_mobile":"","title":"","at":"","at_j":"","valid_until":"","valid_until_j":"","build_id":0,"ref_id":0,"wc_order_id":0,"subtotal":0,"discount":0,"tax_pct":0,"tax":0,"total":0,"paid":0,"remaining":0,"void_reason":"","ship_state":"","sent_at":"","sent_at_j":"","delivered_at":"","delivered_at_j":"","delivered_by":"","lines":0,"ship_to":{},"notes":"","customer_address":"","customer_national_id":"","items":[],"payments":[]}""",
        ["payments"] = """{"direction":"in","amount":0,"method":"cash","methodText":"","account":"","at":"","at_j":"","customer_id":0,"customer_name":"","vendor_id":0,"vendor_name":"","via_id":0,"via_name":"","via_account":"","confirmed":1,"confirmed_at":"","confirmed_at_j":"","confirmed_by":"","invoice_id":0,"invoice_no":null,"purchase_id":0,"category":"","tx":"","notes":"","cheque":null}""",
        ["ships"] = """{"part_name":"","serial":"","problem":"","sent_at":"","sent_at_j":"","tracking":"","vendor_id":0,"vendor_name":"","vendor_reply":"","received_at":"","received_at_j":"","fix_notes":"","back_part":"","back_serial":"","shelf":"","picked_up":0,"owner":"","customer_id":0,"customer_name":"","ref":"","customer_reply":"","state":"sent","stateText":""}""",
        ["shortages"] = """{"ans_note":"","invoice_id":0,"asked_by":0,"history":[],"name":"","qty":1,"kind":"other","kindText":"","ref":"","customer_id":0,"customer_name":"","status":"open","statusText":"","note":"","vendor_id":0,"vendor_name":"","who":"","created_j":""}""",
        // (made by this person, who may still change it; its steps' buttons wait for the site)
        ["tasks"] = """{"title":"","body":"","status":"open","statusText":"در جریان","progress":0,"percent":0,"priority":0,"due_at":"","due_at_j":"","flow_id":0,"flow_name":"","steps":[],"step":0,"marks":[],"confirm":false,"ref_kind":"","ref_id":0,"ref_label":"","customer_id":0,"customer_name":"","customer_mobile":"","created_by":0,"who":"","created_j":"","done_at_j":"","mine":false,"can_act":false,"by_me":true,"boss":true,"log":[]}""",
    };

    public static bool Shows(string kind) => Blank.ContainsKey(kind);

    private void Begin(IReadOnlyList<QueuedCall>? waiting, Func<JsonObject?> config) { _waiting = waiting ?? []; _views = []; _texts = _waiting.Count == 0 ? null : config(); }

    /// <summary>One record as it is with what waits (its own fields only), or null.</summary>
    public JsonObject? One(string kind, long id, IReadOnlyList<QueuedCall> waiting, Func<JsonObject?> config)
    {
        lock (_lock) { Begin(waiting, config); try { return Holds(kind) && View(kind).TryGetValue(id, out var r) ? Named(r.Doc) : null; } finally { Begin(null, () => null); } }
    }

    /// <summary>A kind's records with what waits in the queue laid over them. The rows of the copy itself are never touched.</summary>
    private Dictionary<long, Row> View(string kind)
    {
        var all = Load(kind); if (_waiting.Count == 0) return all;
        if (_views.TryGetValue(kind, out var made)) return made;
        Dictionary<long, Row>? mine = null;
        foreach (var q in _waiting.Where(x => x.Path == "staff/" + kind))
        {
            if (JsonNode.Parse(q.Body) is not JsonObject body) continue;
            if (q.Temp > 0 && Blank.TryGetValue(kind, out var blank))
            {
                var doc = (JsonObject)JsonNode.Parse(blank)!; doc["id"] = q.Temp; Overlay(doc, body);
                foreach (var (k, v) in body) if (!doc.ContainsKey(k) && k is not ("force" or "updated" or "c_name" or "c_mobile" or "c_mobile2")) doc[k] = v?.DeepClone();
                Dress(kind, doc, body); if (kind == "tasks") NewTask(doc, q.At); if (kind == "payments") NewPayment(doc, body, q.At); doc["pending"] = true; if (q.Error is not null) doc["refused"] = true; (mine ??= new(all))[q.Temp] = new Row(doc);
            }
            else if (q.Error is null && Num(body, "id") is > 0 and var id && (mine ?? all).TryGetValue(id, out var row))
            {
                var doc = (JsonObject)row.Doc.DeepClone(); if (!Overlay(doc, body)) continue;
                Dress(kind, doc, body); doc["pending"] = true; (mine ??= new(all))[id] = new Row(doc);
            }
        }
        // an invoice says what was paid on it here, so it is not taken a second time
        if (kind == "invoices")
            foreach (var q in _waiting.Where(x => x.Path == "staff/payments" && x.Error is null))
                if (JsonNode.Parse(q.Body) is JsonObject p && Num(p, "invoice_id") is > 0 and var inv && (mine ?? all).TryGetValue(inv, out var row))
                {
                    var doc = (JsonObject)row.Doc.DeepClone(); doc["waiting_paid"] = Num(doc, "waiting_paid") + (Str(p, "direction") == "out" == (Str(doc, "kind") == "return") ? 1 : -1) * Num(p, "amount"); (mine ??= new(all))[inv] = new Row(doc);
                }
        return _views[kind] = mine ?? all;
    }

    /// <summary>Lays the fields of a save over a record: those the record has, in the record's own form (a number typed in a form arrives as text). True when anything was laid.</summary>
    public static bool Overlay(JsonObject doc, JsonObject body)
    {
        bool any = false;
        foreach (var (k, v) in body)
        {
            if (k is "id" or "updated" or "offline_at" or "force" || !doc.TryGetPropertyValue(k, out var cur)) continue;
            bool number = cur is JsonValue n && n.GetValueKind() == JsonValueKind.Number;
            if (v is null) { if (cur is null || number) { doc[k] = null; any = true; } continue; }
            if (!(cur is null || cur is JsonArray && v is JsonArray || cur is JsonObject && v is JsonObject || cur is JsonValue && v is JsonValue)) continue;
            string text = number && v is JsonValue s && s.GetValueKind() == JsonValueKind.String ? s.ToString().Trim() : "-";
            doc[k] = text == "-" ? v.DeepClone() : decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : 0; any = true;
        }
        return any;
    }

    /// <summary>What the site works out from the fields: the words beside the keys, the Persian dates, an invoice's sums.</summary>
    private void Dress(string kind, JsonObject o, JsonObject body)
    {
        string Text(string key, params string[] at) { JsonNode? n = _texts; foreach (var a in at) n = (n as JsonObject)?[a]; return (n as JsonObject)?[key] is JsonValue v ? v.ToString() : key; }
        foreach (var k in o.Select(p => p.Key).Where(k => k.EndsWith("_j", StringComparison.Ordinal) && o.ContainsKey(k[..^2])).ToList()) o[k] = Jalali(Str(o, k[..^2]));
        if (Num(body, "customer_id") == 0 && Str(body, "c_mobile") is { Length: > 0 } mobile) { o["customer_id"] = 0; o["customer_mobile"] = mobile; o["customer_name"] = Str(body, "c_name"); }
        switch (kind)
        {
            case "customers":
                if (body["mobiles"] is JsonArray m) { o["mobile"] = m.Count > 0 ? m[0]?.ToString() ?? "" : ""; o["mobile2"] = m.Count > 1 ? m[1]?.ToString() ?? "" : ""; }
                o["groupText"] = Text(Str(o, "group"), "groups"); break;
            case "products": o["categoryText"] = Text(Str(o, "category"), "categories"); break;
            case "builds": case "jobs":
                o["statusText"] = Text(Str(o, "status"), kind == "builds" ? "buildStatuses" : "jobStatuses"); o["deviceText"] = Str(o, "device_type") is { Length: > 0 } type ? Text(type, "deviceTypes") : "";
                if (kind == "builds" && Str(o, "invoice_no") is { Length: > 0 } no) o["number"] = no;
                if (kind == "jobs" && o.ContainsKey("labor_price") && o["parts"] is JsonArray used) o["total"] = Math.Max(0, Num(o, "labor_price") - Num(o, "discount") + used.OfType<JsonObject>().Sum(p => Math.Max(1, Num(p, "qty")) * Num(p, "unit_price"))); break;
            case "invoices":
                o["kindText"] = Text(Str(o, "kind"), "acc", "kinds"); o["statusText"] = Text(Str(o, "status"), "acc", "statuses");
                if (o["items"] is JsonArray lines)
                {
                    long sub = 0; foreach (var l in lines.OfType<JsonObject>()) { long line = Num(l, "qty") * Num(l, "unit_price"); l["line_total"] = line; sub += line; }
                    // as the site's MZC_Acc::totals
                    long disc = Math.Min(sub, Math.Max(0, Num(o, "discount"))); decimal.TryParse(Str(o, "tax_pct"), NumberStyles.Number, CultureInfo.InvariantCulture, out var pct);
                    long tax = (long)Math.Round((sub - disc) * pct / 100, MidpointRounding.AwayFromZero), total = sub - disc + tax;
                    o["subtotal"] = sub; o["tax"] = tax; o["total"] = total; o["remaining"] = total - Num(o, "paid"); o["lines"] = lines.Count;
                }
                break;
            case "payments": o["methodText"] = Text(Str(o, "method"), "acc", "methods");
                if (o["cheque"] is JsonObject cheque) { cheque["due_at_j"] = Jalali(Str(cheque, "due_at")); if (Str(cheque, "status").Length == 0) { cheque["status"] = "pending"; cheque["statusText"] = Text("pending", "acc", "chequeStatuses"); } }
                break;
            case "tasks": o["priority"] = IsTrue(o, "priority") || Num(o, "priority") > 0 ? 1 : 0; break;
            case "ships":
                string state = Num(o, "picked_up") != 0 || IsTrue(o, "picked_up") ? "done" : Str(o, "received_at").Length > 0 ? "back" : "sent";
                o["state"] = state; o["stateText"] = state switch { "done" => "تحویل شد", "back" => "برگشته، تحویل نشده", _ => "نزد گارانتی" }; break;
            case "shortages":
                o["kindText"] = Str(o, "kind") switch { "invoice" => "فاکتور", "job" => "سرویس", "build" => "سیستم نو", _ => "سایر" };
                o["statusText"] = Str(o, "status") switch { "open" => "درخواست تازه", "looking" => "در حال پیدا کردن", "bought" => "خریداری شد", "arrived" => "رسید", "cancelled" => "لغو شد", var s => s }; break;
        }
    }

    /// <summary>What the site fills in when it books a payment: the day, whose invoice it was for, and that money sent to a bank account waits for someone to see it there.</summary>
    private void NewPayment(JsonObject o, JsonObject body, DateTime at)
    {
        if (Str(o, "at").Length == 0) { o["at"] = at.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); o["at_j"] = Jalali(Str(o, "at")); }
        if (Num(o, "customer_id") == 0 && Num(o, "invoice_id") is > 0 and var inv && Holds("invoices") && View("invoices").TryGetValue(inv, out var v)) o["customer_id"] = Num(v.Doc, "customer_id");
        if (Num(o, "vendor_id") == 0 && Num(o, "purchase_id") is > 0 and var buy && Holds("purchases") && View("purchases").TryGetValue(buy, out var u)) o["vendor_id"] = Num(u.Doc, "vendor_id");
        if (!body.ContainsKey("confirmed")) o["confirmed"] = Str(o, "direction") == "in" && Str(o, "method") is "card" or "transfer" ? 0 : 1;
    }

    /// <summary>What the site fills in when it makes a task: the steps and name of its workflow, the record it is about, and whose turn it is (as MZC_Tasks::acts: the first step's people, or its maker's when it names nobody).</summary>
    private void NewTask(JsonObject o, DateTime at)
    {
        var me = _texts?["me"] as JsonObject; long uid = me is null ? 0 : Num(me, "id"); o["created_by"] = uid; o["who"] = me is null ? "" : Str(me, "name");
        o["created_j"] = Jalali(at.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) + at.ToString(" HH:mm", CultureInfo.InvariantCulture);
        string kind = Str(o, "ref_kind"), no = "";
        if (kind is "build" or "job" && Holds(kind + "s") && View(kind + "s").TryGetValue(Num(o, "ref_id"), out var about))
        {
            var r = about.Doc; no = kind == "build" && Str(r, "invoice_no") is { Length: > 0 } inv ? inv : Str(r, "service_no");
            o["ref_label"] = string.Join(' ', new[] { kind == "build" ? "سیستم" : "سرویس", no, "—", Str(r, kind == "build" ? "title" : "device") }.Where(x => x.Length > 0)).Trim(' ', '—');
            if (Num(o, "customer_id") == 0) { o["customer_id"] = Num(r, "customer_id"); o["customer_name"] = Str(r, "customer_name"); o["customer_mobile"] = Str(r, "customer_mobile"); }
        }
        if (Num(o, "flow_id") is > 0 and var flow && Holds("flows") && View("flows").TryGetValue(flow, out var f))
        {
            o["flow_name"] = Str(f.Doc, "name"); o["steps"] = f.Doc["steps"]?.DeepClone() ?? new JsonArray(); o["boss"] = false;   // its steps are the workflow's: nothing to change before it is made
            if (Str(o, "title").Length == 0) o["title"] = Str(f.Doc, "name") + (no.Length > 0 ? " — " + no : "");
        }
        if ((o["steps"] as JsonArray)?.FirstOrDefault() is not JsonObject first) return;
        bool Has(string list, Func<string, bool> mine) => first[list] is JsonArray l && l.Any(x => x is not null && mine(x is JsonObject n ? Str(n, "id") + Str(n, "key") : x.ToString()));
        var roles = (me?["roles"] as JsonArray)?.OfType<JsonObject>().Select(r => Str(r, "key")).ToHashSet() ?? [];
        o["mine"] = !Has("users", _ => true) && !Has("roles", _ => true) || Has("users", x => x == uid.ToString(CultureInfo.InvariantCulture)) || Has("roles", roles.Contains);
    }

    internal static string Jalali(string day)
    {
        if (day.Length < 10 || !DateTime.TryParseExact(day[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) || d.Year < 1900) return "";
        var c = new PersianCalendar(); return string.Create(CultureInfo.InvariantCulture, $"{c.GetYear(d):0000}/{c.GetMonth(d):00}/{c.GetDayOfMonth(d):00}");
    }
}
