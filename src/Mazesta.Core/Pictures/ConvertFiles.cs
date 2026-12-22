namespace Mazesta.Core.Pictures;

/// <summary>Which files the converter takes, and the names of what it makes: always a new file (or, for many pages, a new folder) beside the original.</summary>
public static class ConvertFiles
{
    // tools/win11-menu/MazestaShell.cpp keeps the same list for Explorer's entry
    public static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif", ".avif", ".pdf", ".psd", ".psb"];

    public static bool Takes(string path) => Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the file already is what it would become ("jpg" and "jpeg" are one).</summary>
    public static bool Already(string path, string to) => Path.GetExtension(path).ToLowerInvariant() is var e && (e == ".jpeg" ? ".jpg" : e) == to;

    /// <summary>"photo.psd" to "photo.jpg", or "photo (2).jpg" when that name is taken; an empty extension names a folder.</summary>
    public static string Beside(string source, string to, Func<string, bool> taken)
    {
        string stem = Path.Combine(Path.GetDirectoryName(source) ?? "", Path.GetFileNameWithoutExtension(source)), path = stem + to;
        for (int n = 2; taken(path); n++) path = $"{stem} ({n}){to}";
        return path;
    }

    /// <summary>"book - 007.jpg" inside the pages' folder, with as many digits as the last page has, so that every program lists them in order.</summary>
    public static string PageName(string source, int page, int pages, string to) => $"{Path.GetFileNameWithoutExtension(source)} - {page.ToString("D" + pages.ToString(System.Globalization.CultureInfo.InvariantCulture).Length, System.Globalization.CultureInfo.InvariantCulture)}{to}";
}
