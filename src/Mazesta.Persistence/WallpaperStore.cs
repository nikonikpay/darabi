using System.Text.Json;
using Mazesta.Core.Wallpaper;
namespace Mazesta.Persistence;

/// <summary>What the wallpaper process is doing, per screen: the file and why it stands still (null: playing).</summary>
public sealed record WallpaperScreenState(string Monitor, string Source, string? Paused, string? Error);
public sealed record WallpaperState(int ProcessId, string? Conflict, List<WallpaperScreenState> Screens);

public static class WallpaperStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };
    public static string SettingsFile(AppPaths paths) => Path.Combine(paths.ConfigDir, "wallpaper.json");
    public static string StateFile(AppPaths paths) => Path.Combine(paths.ConfigDir, "wallpaper-state.json");

    public static WallpaperSettings Load(AppPaths paths) => (Read<WallpaperSettings>(SettingsFile(paths)) ?? new()).Normalize();
    public static void Save(AppPaths paths, WallpaperSettings settings) => Write(SettingsFile(paths), settings.Normalize());
    public static WallpaperState? State(AppPaths paths) => Read<WallpaperState>(StateFile(paths));
    public static void Save(AppPaths paths, WallpaperState state) => Write(StateFile(paths), state);

    private static T? Read<T>(string file) where T : class
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<T>(File.ReadAllText(file), Options) : null; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    // written beside and moved over, so the other process never reads half a file
    private static void Write<T>(string file, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".new", JsonSerializer.Serialize(value, Options));
        File.Move(file + ".new", file, true);
    }
}
