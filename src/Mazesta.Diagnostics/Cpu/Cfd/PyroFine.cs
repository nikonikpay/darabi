using System.Runtime.CompilerServices; using System.Runtime.Intrinsics;
namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>
/// The fine explosion (<see cref="PyroSetup.Fine"/>): the same equations solved with less error and with arithmetic, not the memory's speed,
/// as what holds the processor back - so that a processor with many cores shows them.
///
/// Advection: everything carried is read at its point of departure by cubic interpolation over 64 cells (Lagrange's polynomial, third-order
/// accurate, held within the eight values round the point), in place of the linear one with a correction; the flow keeps its small eddies,
/// so none are added by formula. Pressure: the same number of sweeps, but each over-relaxed by Chebyshev's factors, which brings the error
/// down several times as far; and solved in blocks small enough for a core's own cache, <see cref="Deep"/> sweeps at a time with the
/// neighbours' cells they need worked out again in each block. What a cell gets is the same arithmetic in the same order whatever the
/// blocks or threads, so the bits are too.
/// </summary>
public sealed unsafe partial class PyroSolver
{
    private const int Deep = 4, Bx = 96, By = 16, Bz = 16, Side = 8, Wide = Bx + 4 * Side, High = By + 2 * Deep + 2, Far = Bz + 2 * Deep + 2;
    /// <summary>The largest eigenvalue the over-relaxation is set for. The few slower ones, swells as wide as the box, are left to the start
    /// each step takes from the last one's pressure; set for them too, eighty sweeps left ten times as much of everything else.</summary>
    private const float Slowest = 0.997f;
    private float* _q0, _q1; private readonly float[] _over; private readonly nint[] _desk;   // each thread's own block, twice over

    private static float[] Factors(int sweeps)
    {
        var w = new float[sweeps]; const float r2 = Slowest * Slowest;
        for (int k = 0; k < sweeps; k++) w[k] = k == 0 ? 1 : k == 1 ? 2 / (2 - r2) : 4 / (4 - r2 * w[k - 1]);
        return w;
    }

    /// <summary>One row carried by the flow: the faces each with their own component, the cells' quantities together.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void AdvectFine(int r)
    {
        int y = r % Ny, z = r / Ny; nint dy = _px, dz = (nint)_px * _py;
        for (int x = 0; x <= Nx; x++) { var u = Path(x, y + 0.5f, z + 0.5f, 1); Carry(U, U + 1, At(x, y, z), x - u.X, y - u.Y, z - u.Z); }
        for (int x = 0; x < Nx; x++)
        {
            nint i = At(x, y, z);
            var v = Path(x + 0.5f, y, z + 0.5f, 1); Carry(V, V + 1, i, x - v.X, y - v.Y, z - v.Z);
            var w = Path(x + 0.5f, y + 0.5f, z, 1); Carry(W, W + 1, i, x - w.X, y - w.Y, z - w.Z);
            // The open top and far side have faces of their own beyond the last cell: they take the value beside them.
            if (y == Ny - 1) _b[V][i + dy] = _b[V][i];
            if (z == Nz - 1) _b[W][i + dz] = _b[W][i];
            var c = Path(x + 0.5f, y + 0.5f, z + 0.5f, 1); Carry(T, State, i, x - c.X, y - c.Y, z - c.Z);
        }
    }

    /// <summary>The quantities [from, to) read at one point of departure into cell <paramref name="i"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Carry(int from, int to, nint i, float x, float y, float z)
    {
        // Beside the box's sides the 64 cells are not all there: the eight round the point do.
        if (!(x >= 0 && y >= 0 && z >= 0 && x < Nx - 1 && y < Ny - 1 && z < Nz - 1)) { for (int k = from; k < to; k++) _b[k][i] = Sample(_a[k], x, y, z); return; }
        int ix = (int)x, iy = (int)y, iz = (int)z; nint dy = _px, dz = (nint)_px * _py, corner = At(ix, iy, iz) - 1 - dy - dz;
        var wx = Weights(x - ix); var wy = Weights(y - iy); var wz = Weights(z - iz);
        for (int k = from; k < to; k++)
        {
            float* p = _a[k] + corner; var sum = Vector128<float>.Zero; Vector128<float> low = Vector128.Create(float.MaxValue), high = Vector128.Create(float.MinValue);
            for (int c = 0; c < 4; c++, p += dz)
            {
                var a = Vector128.Load(p); var b = Vector128.Load(p + dy); var d = Vector128.Load(p + 2 * dy); var e = Vector128.Load(p + 3 * dy);
                sum += (a * wy.GetElement(0) + b * wy.GetElement(1) + d * wy.GetElement(2) + e * wy.GetElement(3)) * wz.GetElement(c);
                if (c is 1 or 2) { low = Vector128.Min(low, Vector128.Min(b, d)); high = Vector128.Max(high, Vector128.Max(b, d)); }
            }
            _b[k][i] = MathF.Min(MathF.Max(Vector128.Sum(sum * wx), MathF.Min(low.GetElement(1), low.GetElement(2))), MathF.Max(high.GetElement(1), high.GetElement(2)));
        }
    }

    /// <summary>Lagrange's cubic through the values at -1, 0, 1 and 2, at <paramref name="f"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Weights(float f)
    {
        float a = f + 1, b = f - 1, c = f - 2;
        return Vector128.Create(f * b * c * (-1f / 6), a * b * c * 0.5f, a * f * c * -0.5f, a * f * b * (1f / 6));
    }

    private int Blocks => ((Nx + Bx - 1) / Bx) * ((Ny + By - 1) / By) * ((Nz + Bz - 1) / Bz);

    /// <summary>The next <see cref="Deep"/> sweeps of one block, from the last two iterates (_p1, _p0) into the next two (_q1, _q0).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Relax(int block, int sweep, float* desk)
    {
        int nx = (Nx + Bx - 1) / Bx, ny = (Ny + By - 1) / By, x0 = block % nx * Bx, y0 = block / nx % ny * By, z0 = block / (nx * ny) * Bz;
        int x1 = Math.Min(Nx, x0 + Bx), y1 = Math.Min(Ny, y0 + By), z1 = Math.Min(Nz, z0 + Bz), from = Math.Max(0, x0 - Side), to = Math.Min(Nx, x1 + Side);
        const nint dy = Wide, dz = Wide * High;
        // A cell's place on the desk; eight cells more at the sides than the sweeps need, so that whole vectors do.
        nint On(int x, int y, int z) => x - x0 + 2 * Side + dy * (y - y0 + Deep + 1 + (nint)High * (z - z0 + Deep + 1));
        float* now = desk, last = desk + Wide * High * Far;
        for (int z = Math.Max(0, z0 - Deep) - 1; z <= Math.Min(Nz, z1 + Deep); z++)
            for (int y = Math.Max(0, y0 - Deep) - 1; y <= Math.Min(Ny, y1 + Deep); y++)
            {
                nint g = At(from - 1, y, z), l = On(from - 1, y, z); int n = to - from + 2;
                new ReadOnlySpan<float>(_p0 + g, n).CopyTo(new(now + l, n)); new ReadOnlySpan<float>(_p1 + g, n).CopyTo(new(last + l, n));
            }
        var sixth = Vector256.Create(1f / 6);
        for (int s = 0; s < Deep; s++)
        {
            int more = Deep - 1 - s; var over = Vector256.Create(_over[sweep + s]);
            for (int z = Math.Max(0, z0 - more); z < Math.Min(Nz, z1 + more); z++)
                for (int y = Math.Max(0, y0 - more); y < Math.Min(Ny, y1 + more); y++)
                {
                    float* p = now + On(from, y, z), q = last + On(from, y, z); nint g = At(from, y, z);
                    if (_plain[y + Ny * z])
                        for (int x = from; x < to; x += 8, p += 8, q += 8, g += 8)
                        {
                            var mean = (Vector256.Load(p - 1) + Vector256.Load(p + 1) + Vector256.Load(p - dy) + Vector256.Load(p + dy) + Vector256.Load(p - dz) + Vector256.Load(p + dz) - Vector256.Load(_div + g)) * sixth;
                            var old = Vector256.Load(q); Vector256.Store((mean - old) * over + old, q);
                        }
                    else
                        for (int x = from; x < to; x += 8, p += 8, q += 8, g += 8)
                        {
                            var sum = Vector256.Load(_w6[0] + g) * Vector256.Load(p - 1) + Vector256.Load(_w6[1] + g) * Vector256.Load(p + 1) + Vector256.Load(_w6[2] + g) * Vector256.Load(p - dy)
                                    + Vector256.Load(_w6[3] + g) * Vector256.Load(p + dy) + Vector256.Load(_w6[4] + g) * Vector256.Load(p - dz) + Vector256.Load(_w6[5] + g) * Vector256.Load(p + dz);
                            var old = Vector256.Load(q); Vector256.Store(((sum - Vector256.Load(_div + g)) * Vector256.Load(_inv + g) - old) * over + old, q);
                        }
                }
            var t = now; now = last; last = t;
        }
        for (int z = z0; z < z1; z++)
            for (int y = y0; y < y1; y++)
            {
                nint g = At(x0, y, z), l = On(x0, y, z);
                new ReadOnlySpan<float>(now + l, x1 - x0).CopyTo(new(_q0 + g, x1 - x0)); new ReadOnlySpan<float>(last + l, x1 - x0).CopyTo(new(_q1 + g, x1 - x0));
            }
    }

    private void SolveFine(int worker)
    {
        for (int sweep = 0; sweep < _s.Pressure; sweep += Deep)
        {
            int at = sweep; float* desk = (float*)_desk[worker];
            _crew.Each(worker, Blocks, (from, to) => { for (int b = from; b < to; b++) Relax(b, at, desk); });
            _crew.Meet();
            if (worker == 0) { (var a, var b) = ((nint)_p0, (nint)_p1); _p0 = _q0; _p1 = _q1; _q0 = (float*)a; _q1 = (float*)b; }
            _crew.Meet();
        }
    }
}
