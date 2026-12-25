using Mazesta.Core.Health; using Xunit;
namespace Mazesta.Core.Tests;

public class DriverLatencyTests
{
    private static DriverHold One(params double[] ms) { var h = new DriverHolds(); foreach (var m in ms) h.Add("a.sys", m); return h.Read()[0]; }
    [Fact] public void Only_a_long_hold_or_several_are_a_fault() { Assert.Equal(LatencyVerdict.Good, One(0.1, 0.9).Verdict); Assert.Equal(LatencyVerdict.Fair, One(2.5, 2.5).Verdict); Assert.Equal(LatencyVerdict.Bad, One(2.1, 2.1, 2.1).Verdict); Assert.Equal(LatencyVerdict.Bad, One(4).Verdict); }
    [Fact] public void The_worst_driver_is_first_and_a_clock_jump_is_no_driver() { var h = new DriverHolds(); h.Add("slow.sys", 3.9); foreach (var _ in new int[3]) h.Add("often.sys", 2.2); h.Add("ok.sys", 0.01); h.Add("ok.sys", -5); h.Add("ok.sys", 1e9); var r = h.Read(); Assert.Equal(["often.sys", "slow.sys", "ok.sys"], r.Select(x => x.File)); Assert.Equal(1, r[2].Count); }
    [Fact] public void The_part_comes_from_the_file_or_its_inf() { Assert.Equal("net", DriverArea.Of("NDIS.sys", null)); Assert.Equal("gpu", DriverArea.Of("nvlddmkm.sys", "Display")); Assert.Null(DriverArea.Of("x.sys", "System")); }
}
