using System.Text.Json;
namespace Mazesta.Core.Search;

/// <summary>
/// How often, and how lately, each thing was opened from the quick search. An opening counts one, and half of that a month later, so what is used now rises above what
/// was used once a lot. A file's key is its path; the rest have <see cref="KeyOf"/>. Kept only on this PC (the tray writes it as JSON).
/// </summary>
public sealed class QuickUses
{
    public const int Most = 300; private const double HalfDays = 30;
    public sealed record Use(double Score, DateTime At);
    private sealed record Doc(bool? Preview, Dictionary<string, Use>? Uses);
    private readonly Dictionary<string, Use> _uses = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the preview beside the list is open; it is until the user closes it.</summary>
    public bool Preview { get; set; } = true;

    public static string KeyOf(QuickItem i) => $"{i.Kind}:{i.Target} {i.Args}".TrimEnd();
    public static bool IsFile(string key) => key.Length > 2 && (key[1] == ':' && key[2] == '\\' || key.StartsWith(@"\\", StringComparison.Ordinal));

    public double Score(string key, DateTime now) => _uses.TryGetValue(key, out var u) ? u.Score * Math.Pow(0.5, Math.Max(0, (now - u.At).TotalDays) / HalfDays) : 0;

    public void Add(string key, DateTime now)
    {
        _uses[key] = new(Score(key, now) + 1, now);
        if (_uses.Count > Most) foreach (var old in Ranked(now).Skip(Most).ToList()) _uses.Remove(old);
    }

    public void Forget(string key) => _uses.Remove(key);

    /// <summary>The keys, most used first.</summary>
    public IEnumerable<string> Ranked(DateTime now) => _uses.Keys.OrderByDescending(k => Score(k, now)).ToList();

    public string ToJson() => JsonSerializer.Serialize(new Doc(Preview, _uses));

    /// <summary>A missing or damaged file is an empty list: it only orders the results.</summary>
    public static QuickUses Parse(string? json)
    {
        var made = new QuickUses(); Doc? doc = null;
        try { if (!string.IsNullOrWhiteSpace(json)) doc = JsonSerializer.Deserialize<Doc>(json); } catch (JsonException) { }
        made.Preview = doc?.Preview ?? true;
        foreach (var (k, u) in doc?.Uses ?? []) if (u is { Score: > 0 and < 1e6 }) made._uses[k] = u;
        return made;
    }
}
