using Xunit; using Mazesta.Diagnostics.Gpu.Cfd;
namespace Mazesta.Diagnostics.Gpu.Tests;

public class CfdLogoTests
{
    [Theory, InlineData(100, 232), InlineData(225, 810)]   // the explosion's grid and the water's
    public void The_logo_stands_inside_its_grid_and_covers_a_part_of_it(int ny, int nz)
    {
        var logo = new CfdLogo(ny, nz); var (low, high) = logo.Bounds;
        Assert.True(low.Y > 1 && high.Y < ny - 1 && low.Z > 1 && high.Z < nz - 1 && high.X > low.X, $"{low} {high}");
        int front = 0; for (int y = 0; y < ny; y++) for (int z = 0; z < nz; z++) if (logo.Front(y, z)) front++;
        Assert.Equal(logo.Covered, front);
        Assert.InRange(front, ny * nz / 50, ny * nz / 2);
    }
}
