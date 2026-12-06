using Mazesta.Core.Health; using Mazesta.Core.Providers; using Xunit;
namespace Mazesta.Core.Tests;

public class DriveAgeCheckTests
{
    private static DriveHealth Sata(long? hours, ulong cycles = 5, string media = "HDD") => new("WD", null, "Healthy", null, null, null, null, null, hours, Media: media, Smart: [new(12, 100, 100, cycles, 0)]);
    private static DriveHealth Nvme(ulong hours = 1, ulong cycles = 3, ulong written = 500, ulong read = 1_000, int used = 0, ulong unsafeOff = 2)
        => new("Samsung", null, "Healthy", used, null, null, null, null, null, BusType: "NVMe", Nvme: new(0, 35, 100, 10, used, read, written, cycles, hours, unsafeOff, 0, 0));

    [Fact] public void A_drive_with_factory_test_counters_is_new() => Assert.Equal(DriveAge.New, DriveAgeCheck.Of(Nvme()).Verdict);
    [Fact] public void Hours_over_the_limit_make_a_drive_used() => Assert.Equal(DriveAge.Used, DriveAgeCheck.Of(Sata(28_563)).Verdict);
    [Fact] public void Data_written_over_the_limit_makes_an_nvme_used() { var r = DriveAgeCheck.Of(Nvme(written: 40_000_000)); Assert.Equal(DriveAge.Used, r.Verdict); Assert.Equal(DriveAge.Used, r.Signals.Single(s => s.Key == "Written").Verdict); }
    [Fact] public void Any_life_used_makes_an_ssd_used() => Assert.Equal(DriveAge.Used, DriveAgeCheck.Of(Nvme(used: 1)).Verdict);
    [Fact] public void One_hour_and_five_cycles_is_still_new() => Assert.Equal(DriveAge.New, DriveAgeCheck.Of(Sata(1)).Verdict);
    [Fact] public void Two_hours_is_used() => Assert.Equal(DriveAge.Used, DriveAgeCheck.Of(Sata(2)).Verdict);
    [Fact] public void Over_one_gigabyte_read_is_used() => Assert.Equal(DriveAge.Used, DriveAgeCheck.Of(Nvme(read: 2_100)).Verdict);
    [Fact] public void Without_hours_a_drive_is_never_called_new() => Assert.Equal(DriveAge.Unknown, DriveAgeCheck.Of(Sata(null)).Verdict);
}
