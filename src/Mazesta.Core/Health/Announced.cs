namespace Mazesta.Core.Health;

/// <summary>What the tray has already told about each subject (a drive by its serial, an event by its source): a finding is told when it is new, not again while it lasts, and
/// again once it has gone and come back. A second finding on a subject already told about is news too.</summary>
public sealed class Announced
{
    private readonly Dictionary<string, HashSet<string>> _told = [];

    public bool News(string subject, IEnumerable<string> findings)
    {
        var now = findings.ToHashSet(); bool news = !now.IsSubsetOf(_told.GetValueOrDefault(subject) ?? []);
        _told[subject] = now; return news;
    }
}
