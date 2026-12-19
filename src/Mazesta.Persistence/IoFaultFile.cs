using System.Text.Json; using Mazesta.Core.Health;
namespace Mazesta.Persistence;

/// <summary>The storage tests' read/write errors per drive letter (see <see cref="IoLedger"/>). Unreadable means "start over", never a failure.</summary>
public static class IoFaultFile
{
    public static string FileIn(AppPaths paths) => Path.Combine(paths.DataRoot, "tray", "io-errors.json");

    public static Dictionary<string, IoFault> Read(string path)
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, IoFault>>(File.ReadAllText(path)) ?? []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    public static void Write(string path, Dictionary<string, IoFault> all)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, JsonSerializer.Serialize(all)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
