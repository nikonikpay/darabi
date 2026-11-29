namespace Mazesta.Persistence;

/// <summary>
/// The language picked in the setup, which writes it with the time of the install into a file beside the app (it runs elevated, so it cannot be sure whose
/// profile a user's settings are in). Each user's app takes it over once for each install; a language changed in the app afterwards stays.
/// </summary>
public static class SetupChoice
{
    /// <summary>The setup writes this same name (Installer.LanguageFile).</summary>
    public const string FileName = "setup.language";

    /// <summary>Applies the choice in <paramref name="appDir"/> to <paramref name="config"/>; true when the config changed and has to be saved.</summary>
    public static bool Apply(AppConfig config, string appDir)
    {
        string[] words;
        try
        {
            string file = Path.Combine(appDir, FileName);
            if (!File.Exists(file)) return false;
            words = File.ReadAllText(file).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        if (words.Length != 2 || words[0] is not ("fa" or "en") || words[1] == config.SetupStamp) return false;
        config.Language = words[0]; config.SetupStamp = words[1];
        return true;
    }
}
