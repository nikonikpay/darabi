using Xunit; using Mazesta.Diagnostics.Gpu.Cfd;
namespace Mazesta.Diagnostics.Gpu.Tests;

public class BlackbodyTests
{
    /// <summary>CIE standard illuminant A is Planck's law at 2856 K: x = 0.44758, y = 0.40745 (CIE 1931, 2 degrees).</summary>
    [Fact] public void The_colour_at_2856_K_is_illuminant_A()
    {
        var c = Blackbody.Xyz(2856);
        Assert.InRange(c.X, 0.44758 - 0.003, 0.44758 + 0.003);
        Assert.InRange(c.Y, 0.40745 - 0.003, 0.40745 + 0.003);
    }

    [Fact] public void A_hotter_body_is_less_red_and_more_blue()
    {
        var cool = Blackbody.Linear(1200); var warm = Blackbody.Linear(2500); var hot = Blackbody.Linear(4000);
        Assert.Equal(1f, cool.R); Assert.True(cool.G < warm.G && warm.G < hot.G && cool.B <= warm.B && warm.B < hot.B);
    }
}
