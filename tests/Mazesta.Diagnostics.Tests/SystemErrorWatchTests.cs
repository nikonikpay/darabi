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
    private static PciAddress Port(int function) => new(0, 0, 1, function, 0x1022, 0x14BA);
    [Theory] [InlineData(17)] [InlineData(41)] public void A_corrected_pcie_error_names_what_is_there_and_keeps_devices_apart(int id)
    {
        var w = new SystemErrorWatch(new Storage(), new Whea(new HardwareErrorEvent(T0, id, "", Port(3)), new HardwareErrorEvent(T0, id, "", Port(3)), new HardwareErrorEvent(T0, id, "", Port(1))), a => a.Function == 3 ? ["LAN"] : []);
        var found = w.Since(T0, T0);
        Assert.Equal([("00:01.3", 2), ("00:01.1", 1)], found.Select(e => (e.Device!, e.Count)));
        Assert.Equal([["LAN"], []], found.Select(e => e.Parts!.ToArray()));
    }
    [Theory] [InlineData(16)] [InlineData(40)] public void A_fatal_pcie_error_keeps_the_plain_warning(int id)
        => Assert.Equal([new SystemErrors("WHEA", id, null, 1)], new SystemErrorWatch(new Storage(), new Whea(new HardwareErrorEvent(T0, id, "", Port(3))), _ => ["LAN"]).Since(T0, T0));
    [Fact] public void The_address_is_read_from_the_records_named_fields()
    {
        static string Xml(string data) => $"<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System/><EventData>{data}</EventData></Event>";
        Assert.Equal(new PciAddress(0, 0, 1, 3, 0x1022, 0x14BA), WheaErrorSource.PciOf(Xml("<Data Name='PortType'>4</Data><Data Name='Bus'>0x0</Data><Data Name='Device'>0x1</Data><Data Name='Function'>0x3</Data><Data Name='Segment'>0x0</Data><Data Name='VendorID'>0x1022</Data><Data Name='DeviceID'>0x14ba</Data>")));
        Assert.Null(WheaErrorSource.PciOf(Xml("<Data Name='ApicId'>0</Data><Data Name='MCABank'>5</Data>")));
        Assert.Null(WheaErrorSource.PciOf(Xml("<Data Name='FRUText'>&#x1;</Data>")));
    }
}
