using Mazesta.Core.Health; using Xunit;
namespace Mazesta.Core.Tests;

public class IoLedgerTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact] public void Errors_count_up_and_fade_after_the_quiet_time()
    {
        var e = IoLedger.Record(IoLedger.Record(null, T), T.AddDays(1));
        Assert.Equal(2, e.Count); Assert.NotNull(IoLedger.View(e, T.AddDays(10)));
        Assert.Null(IoLedger.View(e, T.AddDays(1) + CableLedger.Quiet));
    }

    [Fact] public void Setting_aside_hides_them_and_only_a_later_error_warns_again()
    {
        var e = IoLedger.Aside(IoLedger.Record(null, T), T.AddDays(2));
        Assert.Null(IoLedger.View(e, T.AddDays(3)));
        var again = IoLedger.Record(e, T.AddDays(4));
        Assert.Equal(1, again.Count); Assert.NotNull(IoLedger.View(again, T.AddDays(5)));
    }
}
