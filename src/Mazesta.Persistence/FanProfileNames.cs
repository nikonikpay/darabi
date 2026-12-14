namespace Mazesta.Persistence;

/// <summary>Names of saved fan profiles: "Quiet" and "quiet" are one profile, so saving under either writes over it.</summary>
public static class FanProfileNames
{
    /// <summary>The saved name that <paramref name="name"/> means, or <paramref name="name"/> itself when nothing is saved under it.</summary>
    public static string Match(IEnumerable<string> saved, string name) => saved.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? name;
}
