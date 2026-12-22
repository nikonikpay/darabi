using Mazesta.Core.Health; using Mazesta.Diagnostics.Storage; using Mazesta.Diagnostics.Whea; using Xunit;
namespace Mazesta.Diagnostics.Tests;

public class SystemErrorWatchTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private sealed class Storage(params StorageEvent[] events) : IStorageEventSource { public IReadOnlyList<StorageEvent> Since(DateTimeOffset start) => events; }
    private sealed class Whea(params HardwareErrorEvent[] events) : IHardwareErrorSource { public IReadOnlyList<HardwareErrorEvent> Since(DateTimeOffset start) => events; }
    private static StorageEvent Event(int id, string? device, string provider = "disk") => new(T0, provider, id, "Warning", device, "");

    [Fact] public void Errors_are_grouped_and_told_once_a_day()
    {
        var w = new SystemErrorWatch(new Storage(Event(7, @"\Device\Harddisk1\DR1"), Event(7, @"\Device\Harddisk1\DR1")), new Whea(new HardwareErrorEvent(T0, 17, "")));
        Assert.Equal([new SystemErrors("disk", 7, @"\Device\Harddisk1\DR1", 2), new SystemErrors("WHEA", 17, null, 1)], w.Since(T0, T0));
        Assert.Empty(w.Since(T0, T0.AddHours(23))); Assert.Equal(2, w.Since(T0, T0.AddHours(24)).Count);
    }
    [Fact] public void An_unplugged_stick_is_not_an_error()
        => Assert.Equal(["disk"], new SystemErrorWatch(new Storage(Event(153, "Disk 2"), Event(157, @"\Device\Harddisk2\DR9"), Event(51, @"\Device\Harddisk2\DR9"), Event(140, null, "Ntfs"), Event(153, "Disk 0")), new Whea()).Since(T0, T0).Select(e => e.Source));
    [Fact] public void A_finding_is_told_when_new_and_when_it_comes_back()
    {
        var a = new Announced(); Assert.False(a.News("A", [])); Assert.True(a.News("A", ["BadSectors"])); Assert.False(a.News("A", ["BadSectors"])); Assert.False(a.News("B", []));
        Assert.True(a.News("A", ["BadSectors", "AttrFailing"])); Assert.False(a.News("A", ["BadSectors"])); a.News("A", []); Assert.True(a.News("A", ["BadSectors"]));
    }
}
