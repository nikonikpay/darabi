using Xunit; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Cfd;
namespace Mazesta.Diagnostics.Gpu.Tests;

public class CfdLogoTests
{
    [Fact] public void The_logo_stands_inside_every_tunnel_clear_of_the_inlet_and_the_sides()
    {
        foreach (var g in CfdCases.Grids)
        {
            var logo = new CfdLogo(g); var (low, high) = logo.Bounds;
            Assert.True(low.X > 16 && high.X < g.Nx / 2f, $"{g.Id}: {low} {high}");
            Assert.True(low.Y > 1 && high.Y < g.Ny - 1 && low.Z > 1 && high.Z < g.Nz - 1, $"{g.Id}: {low} {high}");
            // It blocks a real part of the tunnel's cross-section, and not its whole width.
            Assert.InRange(logo.Covered, g.Ny * g.Nz / 50, g.Ny * g.Nz / 3);
            int solid = 0; for (int y = 0; y < g.Ny; y++) for (int z = 0; z < g.Nz; z++) if (logo.Solid((int)low.X, y, z)) solid++;
            Assert.Equal(logo.Covered, solid);
        }
    }
}
