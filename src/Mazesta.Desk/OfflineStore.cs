using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace Mazesta.Desk;

/// <summary>A call that could not reach the site and waits to be sent: its own id (the site books a repeated id once), the route, the body, and the site's refusal when it said no.
/// <paramref name="Temp"/>: the number a record made here goes by until the site gives it one. <paramref name="Edited"/>: it was changed after it was first tried.</summary>
public sealed record QueuedCall(string Id, string Path, string Body, DateTime At, string? Error = null, string User = "", string Server = "", long Temp = 0, bool Edited = false);

/// <summary>Calls made while the site cannot be reached, kept in one file next to the program (sealed with the Windows user's key; no database, nothing to install). Only a new payment and a
/// draft invoice may wait: finalising, voiding and deleting need the site's numbering and checks, so they are refused offline instead of queued.
/// A record made here has a number of its own at once, so what is made next can point at it; when the site books it, its real number takes that one's place in everything still waiting. A call
/// that points at a record the site has not booked yet is never sent.</summary>
public sealed partial class OfflineQueue
{
    private readonly string _file; private readonly object _lock = new(); private List<QueuedCall> _items = [];

    public OfflineQueue(string file)
    {
        _file = file;
        try { _items = JsonSerializer.Deserialize<List<QueuedCall>>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser))) ?? []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or CryptographicException) { _items = []; }
    }

    /// <summary>True for what may wait for the site: a NEW payment, and a new record or a change of an existing one of the kinds that keep versions (a person's own version and the other person's both stay in the
    /// record's history, so a change made offline loses nothing). Finalising, voiding and deleting need the site's numbering and checks; changing a payment would move money, so those are refused.</summary>
    public static bool Queueable(string method, string path, string? body)
    {
        bool versioned = path is "staff/invoices" or "staff/customers" or "staff/products" or "staff/builds" or "staff/jobs" or "staff/ships" or "staff/shortages";
        // a call with a customer, and a task or a step of one, only add to a record: they wait like a new payment
        if (method != "POST" || !(versioned || path is "staff/payments" or "staff/calls" or "staff/tasks" or "staff/tasks/act")) return false;
        try
        {
            using var d = JsonDocument.Parse(string.IsNullOrEmpty(body) ? "{}" : body);
            if (d.RootElement.ValueKind != JsonValueKind.Object) return false;
            if (versioned) return true;
            if (!d.RootElement.TryGetProperty("id", out var id)) return true;
            return id.ValueKind == JsonValueKind.Null || (id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out long n) && (n == 0 || path == "staff/tasks" && IsTemp(n)));   // (a task still in the queue is changed there)
        }
        catch (JsonException) { return false; }
    }

    public int Pending { get { lock (_lock) return _items.Count(x => x.Error is null); } }
    public IReadOnlyList<QueuedCall> Refused { get { lock (_lock) return _items.Where(x => x.Error is not null).ToList(); } }

    /// <summary>This person's calls for this site, refused ones too, oldest first.</summary>
    public IReadOnlyList<QueuedCall> Of(string user, string server) { lock (_lock) return _items.Where(x => Mine(x, user, server)).ToList(); }
    private static bool Mine(QueuedCall x, string user, string server) => (x.User == "" || x.User == user) && (x.Server == "" || x.Server == server);

    private int _version;
    /// <summary>Counts the changes of the queue: the pages show what waits in it.</summary>
    public int Version => Volatile.Read(ref _version);

    public QueuedCall Add(string path, string body, string user = "", string server = "", string? id = null, bool temp = false)
    {
        lock (_lock)
        {
            var q = new QueuedCall(id ?? Guid.NewGuid().ToString("N"), path, body, DateTime.Now, null, user, server, temp ? NewTemp() : 0);
            _items.Add(q); Save(); return q;
        }
    }

    /// <summary>Drops a refused call the person has seen. What pointed at the record it would have made cannot go any more: it is marked refused, for the person to see.</summary>
    public void Discard(string id) { lock (_lock) { _items.RemoveAll(x => x.Id == id); Settle(); Save(); } }

    /* ---------- the numbers records go by before the site has given them one ---------- */

    // far above any number of the site's, and below 2^53, which the pages' numbers hold exactly
    private const long TempFrom = 8_000_000_000_000_000, TempTo = 9_007_199_254_740_991;
    private const string Orphan = "پرونده‌ای که این مورد به آن وصل است دیگر در صف نیست؛ بازش کنید و پروندهٔ درست را انتخاب کنید، یا از صف حذفش کنید.";
    [GeneratedRegex(@"(?<!\d)[89]\d{15}(?!\d)")] private static partial Regex Long16();
    private readonly Dictionary<long, long> _real = [];   // what the site numbered since the program opened: a page still open holds the first number
    private long _lastTemp;

    private static bool IsTemp(long n) => n is >= TempFrom and <= TempTo;
    private long NewTemp() => _lastTemp = Math.Max(Math.Max(_lastTemp, _items.Count == 0 ? 0 : _items.Max(x => x.Temp)) + 1, TempFrom + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    /// <summary>A number standing where records are named: any plain number, and a written one in a field that holds an id (a serial of 16 digits is left alone).</summary>
    private static long TempOf(string key, JsonNode? v) => v is JsonValue x && (x.GetValueKind() == JsonValueKind.Number || (x.GetValueKind() == JsonValueKind.String && (key is "id" or "record" || key.EndsWith("_id", StringComparison.Ordinal))))
        && long.TryParse(x.ToString(), out long n) && IsTemp(n) ? n : 0;

    private static void Walk(JsonNode? node, Func<long, long> to)
    {
        if (node is JsonObject o) { foreach (var (k, v) in o.ToList()) if (TempOf(k, v) is > 0 and var n) { if (to(n) is var r && r != n) o[k] = r; } else Walk(v, to); }
        else if (node is JsonArray a) for (int i = 0; i < a.Count; i++) if (TempOf("", a[i]) is > 0 and var n) { if (to(n) is var r && r != n) a[i] = r; } else Walk(a[i], to);
    }

    private static string Swap(string body, Func<long, long> to)
    {
        if (!Long16().IsMatch(body)) return body;
        try { var node = JsonNode.Parse(body); Walk(node, to); return node?.ToJsonString() ?? body; } catch (JsonException) { return body; }
    }

    /// <summary>The numbers in a call's body, or in a route, that no site knows.</summary>
    public static IReadOnlyList<long> TempsIn(string? text, bool route = false)
    {
        var all = new List<long>(); if (string.IsNullOrEmpty(text)) return all;
        if (route) { foreach (Match m in Long16().Matches(text)) if (IsTemp(long.Parse(m.Value))) all.Add(long.Parse(m.Value)); }
        else Swap(text, n => { all.Add(n); return n; });
        return all;
    }

    /// <summary>A call from a page opened before the site gave the record its number: the real one in place of the first.</summary>
    public string Real(string text, bool route = false)
    {
        lock (_lock) return _real.Count == 0 ? text : route ? Long16().Replace(text, m => _real.TryGetValue(long.Parse(m.Value), out long r) ? r.ToString() : m.Value) : Swap(text, n => _real.GetValueOrDefault(n, n));
    }

    /// <summary>The waiting call that makes this record, if it is this person's.</summary>
    public QueuedCall? Making(long temp, string user, string server) { lock (_lock) return _items.FirstOrDefault(x => x.Temp == temp && Mine(x, user, server)); }

    /// <summary>A change of a record that is itself still waiting: it goes into the call that makes it. Null when that call is not here.</summary>
    public QueuedCall? Merge(long temp, string path, string change, string user, string server)
    {
        lock (_lock)
        {
            int at = _items.FindIndex(x => x.Temp == temp && x.Path == path && Mine(x, user, server));
            if (at < 0 || JsonNode.Parse(_items[at].Body) is not JsonObject body || JsonNode.Parse(change) is not JsonObject edit) return null;
            string Of(string k) => edit[k]?.ToString() ?? "";
            if (Of("customer_id") is not ("" or "0")) foreach (var k in new[] { "c_mobile", "c_mobile2", "c_name" }) body.Remove(k);   // another customer was chosen
            else if (Of("c_mobile").Length > 0) body.Remove("customer_id");
            else if (body.ContainsKey("c_mobile")) edit.Remove("customer_id");   // still the one typed before
            foreach (var (k, v) in edit) if (k is not ("id" or "updated" or "force" or "offline_at")) body[k] = v?.DeepClone();
            _items[at] = _items[at] with { Body = body.ToJsonString(), At = DateTime.Now, Error = null, Edited = true };
            Settle(); Save(); return _items[at];
        }
    }

    /// <summary>The site has booked a waiting call: the record's own number goes everywhere the first one stood. When the site holds the record as it was before a change made here (it was booked by an
    /// earlier try whose answer was lost, or the change was made while it was on its way), the call becomes that change.</summary>
    public void Booked(QueuedCall sent, long real, string? updated, bool duplicate)
    {
        lock (_lock)
        {
            int at = _items.FindIndex(x => x.Id == sent.Id); if (at < 0) return;
            var now = _items[at];
            if (sent.Temp > 0 && real > 0)
            {
                _real[sent.Temp] = real;
                if ((now.Body != sent.Body || (duplicate && sent.Edited)) && JsonNode.Parse(now.Body) is JsonObject body)
                {
                    body["id"] = real; body["updated"] = updated;
                    _items[at] = now with { Id = Guid.NewGuid().ToString("N"), Body = body.ToJsonString(), Temp = 0, Edited = false, Error = null };
                }
                else _items.RemoveAt(at);
                for (int i = 0; i < _items.Count; i++) if (Swap(_items[i].Body, n => n == sent.Temp ? real : n) is var b && b != _items[i].Body) _items[i] = _items[i] with { Body = b };
            }
            else _items.RemoveAt(at);
            Save();
        }
    }

    /// <summary>A call that points at a record nothing here will make any more is refused with the reason, not left waiting for ever.</summary>
    private void Settle()
    {
        for (int i = 0; i < _items.Count; i++)
            if (_items[i].Error is null && TempsIn(_items[i].Body).Any(n => !_items.Exists(x => x.Temp == n))) _items[i] = _items[i] with { Error = Orphan };
    }

    /// <summary>Sends the waiting calls oldest first with <paramref name="send"/> (status, error). A call that got through leaves the queue; one the site refused (4xx) stays, marked, for the
    /// person to see; one whose record a colleague has open (423) waits for the next run, and so does what follows it for that record; the run stops at the first call that could not reach the site (status 0), whose sign-in ran out (401) or that failed on the site's side (5xx): the rest wait, in order.</summary>
    public async Task<(int Sent, int Refused, bool Stopped)> FlushAsync(Func<QueuedCall, Task<(int Status, string? Error)>> send, string owner = "", string server = "")
    {
        int sent = 0, refused = 0; var held = new HashSet<string>(); Held = null;
        while (true)
        {
            // a call goes out only under the person who made it (the site checks the roles of whoever is signed in) and only to the site it was made for (a test site and the
            // real one may share a user name); an old call with no name or site goes under anyone. One that points at a record not booked yet waits for it
            QueuedCall? next; lock (_lock) next = _items.FirstOrDefault(x => x.Error is null && Mine(x, owner, server) && TempsIn(x.Body).Count == 0 && !held.Contains(Record(x)));
            if (next is null) return (sent, refused, false);
            var (status, error) = await send(next);
            if (status is 0 or 401 || status >= 500) return (sent, refused, true);
            if (status == 423) { held.Add(Record(next)); Held = error; continue; }
            lock (_lock)
            {
                int at = _items.FindIndex(x => x.Id == next.Id);   // (gone already when Booked took it)
                if (status is >= 200 and < 300) { sent++; if (at >= 0) _items.RemoveAt(at); }
                else if (at >= 0 && _items[at].Body == next.Body) { _items[at] = _items[at] with { Error = error ?? ("کد " + status) }; refused++; }   // (one corrected while it was on its way is tried again)
                Save();
            }
        }
    }

    /// <summary>What the site said of a call that waits because a colleague has its record open; null when none does.</summary>
    public string? Held { get; private set; }
    /// <summary>The record a call changes ("jobs:12"; "staff/jobs/status" is about the same one); a new record is only itself.</summary>
    private static string Record(QueuedCall q) => JsonNode.Parse(q.Body) is JsonObject o && o["id"]?.ToString() is { Length: > 0 } id and not "0" ? q.Path.Split('/').ElementAtOrDefault(1) + ":" + id : q.Id;

    private void Save()
    {
        Interlocked.Increment(ref _version);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            string temp = _file + ".tmp";
            File.WriteAllBytes(temp, ProtectedData.Protect(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(_items)), null, DataProtectionScope.CurrentUser));
            File.Move(temp, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
