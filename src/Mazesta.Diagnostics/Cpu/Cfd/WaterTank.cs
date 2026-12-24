namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>The solver in an open tank with a solid body in it: water that stands at the start, let go, and strikes the body from any side.
/// The vessels of the older sizes are a flat shape as deep everywhere; here each cell may be solid. Sorting, densities and forces are the same
/// code.</summary>
public sealed unsafe partial class WaterSolver
{
    /// <summary>The tank's time step. Its water moves at a quarter of the speed of sound at most, so sound may cross four tenths of the
    /// kernel's length in one.</summary>
    internal const float TankDt = 0.4f * H / (Sound + 4);
    private readonly bool[]? _start, _solid;

    private static bool[]? Cells(Func<int, int, int, bool>? of, int w, int h, int d)
    {
        if (of is null) return null;
        var cells = new bool[w * h * d]; for (int z = 0; z < d; z++) for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) cells[x + w * (y + h * z)] = of(x, y, z);
        return cells;
    }

    private bool Blocked(int x, int y, int z) => _solid is not null && _solid[x + _v.Width * (y + _v.Height * z)];
    private bool Free(int x, int y, int z) => (uint)x < _v.Width && (uint)y < _v.Height && (uint)z < _v.Depth && !Blocked(x, y, z);

    private void FillTank()
    {
        for (int z = 0; z < _v.Depth; z++) for (int y = 0; y < _v.Height; y++) for (int x = 0; x < _v.Width; x++)
            if (_start![x + _v.Width * (y + _v.Height * z)]) Add(x + 0.5f, y + 0.5f, z + 0.5f, 0, 0);
    }

    private void MoveInTank(int from, int to)
    {
        const float Wall = 0.05f * Sound * Sound / H, Top = Sound * 0.5f;
        for (int i = from; i < to; i++)
        {
            float x = _x[i], y = _y[i], z = _z[i]; int cx = (int)x, cy = (int)y, cz = (int)z; float fx = x - cx, fy = y - cy, fz = z - cz;
            // A wall pushes back on a particle closer to it than half a spacing.
            float ax = _ax[i] + (fx < 0.5f ? Free(cx - 1, cy, cz) ? 0 : Wall * (0.5f - fx) : Free(cx + 1, cy, cz) ? 0 : Wall * (0.5f - fx));
            float ay = _ay[i] + (fy < 0.5f ? Free(cx, cy - 1, cz) ? 0 : Wall * (0.5f - fy) : Free(cx, cy + 1, cz) ? 0 : Wall * (0.5f - fy));
            float az = _az[i] + (fz < 0.5f ? Free(cx, cy, cz - 1) ? 0 : Wall * (0.5f - fz) : Free(cx, cy, cz + 1) ? 0 : Wall * (0.5f - fz));
            float u = _u[i] + TankDt * ax, w = _w[i] + TankDt * ay, s = _s[i] + TankDt * az, speed = MathF.Sqrt(u * u + w * w + s * s);
            if (speed > Top) { float k = Top / speed; u *= k; w *= k; s *= k; }
            // Axis by axis: a move that would end in a wall is not made, and the speed along it lost.
            float nx = x + TankDt * u; int ix = (int)MathF.Floor(nx); if (!Free(ix, cy, cz)) { nx = x; ix = cx; u = 0; }
            float ny = y + TankDt * w; int iy = (int)MathF.Floor(ny); if (!Free(ix, iy, cz)) { ny = y; iy = cy; w = 0; }
            float nz = z + TankDt * s; if (!Free(ix, iy, (int)MathF.Floor(nz))) { nz = z; s = 0; }
            _x[i] = nx; _y[i] = ny; _z[i] = nz; _u[i] = u; _w[i] = w; _s[i] = s;
        }
    }
}
