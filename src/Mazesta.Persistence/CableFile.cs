using System.Text.Json; using Mazesta.Core.Health;
namespace Mazesta.Persistence;

/// <summary>The cable-error counts kept per drive (see <see cref="CableLedger"/>), a small file beside the check log; the tray writes it, the storage page reads it. Unreadable means "start over", never a failure.</summary>
public static class CableFile
{
    public static string FileIn(AppPaths paths) => Path.Combine(paths.DataRoot, "tray", "cable-errors.json");
    public static string KeyOf(Core.Providers.DriveHealth d) => d.Serial ?? d.Name;

    public static Dictionary<string, CableEntry> Read(string path)
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, CableEntry>>(File.ReadAllText(path)) ?? []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    public static void Write(string path, Dictionary<string, CableEntry> all)
    {
        try { File.WriteAllText(path, JsonSerializer.Serialize(all)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
