using System.Diagnostics; using System.Runtime.CompilerServices; using System.Runtime.Intrinsics; using System.Runtime.Intrinsics.X86;
namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>An explosion in a closed box: a ball of gas at <paramref name="Pressure"/> (and any <paramref name="More"/> balls at the same
/// pressure) in a gas at <paramref name="Ambient"/>, density 1 everywhere, in cells.</summary>
public sealed record BlastSetup(int Nx, int Ny, int Nz, double X, double Y, double Z, double Radius, double Pressure = 100, double Ambient = 0.01, Func<int, int, int, bool>? Solid = null,
    IReadOnlyList<(double X, double Y, double Z, double Radius)>? More = null);

/// <param name="MassDrift">How far the box's total mass is from the start's, as a share of it: the walls let nothing out.</param>
public readonly record struct BlastState(double MassDrift, double EnergyDrift, double MinDensity, double MinPressure, bool Finite);

/// <summary>
/// The compressible Euler equations in 3D, as blast and shock programs solve them: finite volumes, second order in space (MUSCL, minmod)
/// and time (two stages), the HLLC flux across every face, double precision. Every cell works out the fluxes of all six of its faces itself,
/// so threads share nothing but the previous values, and the two cells of a face work out the same bits, which conserves mass and energy to
/// rounding. Walls and solid cells reflect: the flux sees the cell's own state mirrored. Nearly all of its work is arithmetic (with
/// divisions and square roots), little of it waiting for memory: the processor's cores set the pace.
/// </summary>
public sealed unsafe class BlastSolver : IDisposable
{
    public const double Gamma = 1.4, Cfl = 0.8;
    private const int G = 8;               // ghost cells at each end of a row (2 are read; 8 keep rows aligned)
    private const int Fields = 16;         // U, W, U1 (5 each) and the solid mask

    private readonly BlastSetup _setup; private readonly PinnedCrew _crew;
    private readonly int _sx, _sy, _rows; private readonly nint _span; private double* _field;
    private readonly double[] _rowSpeed;
    private double _dt, _mass0, _energy0;

    public int Nx => _setup.Nx;
    public int Ny => _setup.Ny;
    public int Nz => _setup.Nz;
    public long Cells => (long)Nx * Ny * Nz;
    public long StepsDone { get; private set; }
    /// <summary>The time the explosion has reached, in the equations' units (a cell is 1 long).</summary>
    public double Time { get; private set; }
    public LbmWidth Width { get; }
    public PinnedCrew Crew => _crew;
    public static long Bytes(int nx, int ny, int nz) => Fields * (long)SpanOf(nx, ny, nz) * sizeof(double);
    private static nint SpanOf(int nx, int ny, int nz) => ((nint)(nx + 2 * G) * (ny + 4) * (nz + 4) + 511) / 512 * 512 + 56;

    public BlastSolver(BlastSetup setup, IReadOnlyList<(ushort Group, ulong Mask)>? processors = null, LbmWidth? width = null)
    {
        if (setup.Nx < 8 || setup.Nx % 8 != 0 || setup.Ny < 2 || setup.Nz < 2) throw new ArgumentException("nx must be a multiple of 8, ny and nz at least 2.", nameof(setup));
        Width = width ?? LbmSolver.BestWidth;
        if (Width > LbmSolver.BestWidth) throw new PlatformNotSupportedException($"This processor does not run {Width}.");
        _setup = setup; _sx = setup.Nx + 2 * G; _sy = setup.Ny + 4; _rows = setup.Ny * setup.Nz; _span = SpanOf(setup.Nx, setup.Ny, setup.Nz);
        _rowSpeed = new double[_rows];
        _field = (double*)FreshMemory.Allocate(Fields * _span * sizeof(double));
        try
        {
            _crew = new PinnedCrew(processors);
            _crew.Run(Initialise);
            (_mass0, _energy0, _, _, _) = Totals();
        }
        catch { Dispose(); throw; }
    }

    private double* U(int k) => _field + k * _span;
    private double* W(int k) => _field + (5 + k) * _span;
    private double* U1(int k) => _field + (10 + k) * _span;
    private double* Solid => _field + 15 * _span;
    private nint At(int x, int y, int z) => x + G + (nint)_sx * (y + 2 + (nint)_sy * (z + 2));

    private void Initialise(int worker)
    {
        // Every row, the ghost ones round the box too: those are solid, so the flux mirrors at them.
        var (from, to) = _crew.Share(worker, _sy * (Nz + 4)); var s = _setup;
        for (int r = from; r < to; r++)
        {
            int y = r % _sy - 2, z = r / _sy - 2; bool outer = y < 0 || y >= Ny || z < 0 || z >= Nz;
            for (int x = -G; x < Nx + G; x++)
            {
                bool solid = outer || x < 0 || x >= Nx || (s.Solid?.Invoke(x, y, z) ?? false);
                bool Within(double cx, double cy, double cz, double radius) { double dx = x + 0.5 - cx, dy = y + 0.5 - cy, dz = z + 0.5 - cz; return dx * dx + dy * dy + dz * dz < radius * radius; }
                bool charged = Within(s.X, s.Y, s.Z, s.Radius);
                if (s.More is not null) foreach (var c in s.More) charged |= Within(c.X, c.Y, c.Z, c.Radius);
                double p = !solid && charged ? s.Pressure : s.Ambient;
                nint i = At(x, y, z);
                Solid[i] = solid ? 1 : 0;
                U(0)[i] = U1(0)[i] = W(0)[i] = 1;
                for (int k = 1; k < 4; k++) U(k)[i] = U1(k)[i] = W(k)[i] = 0;
                U(4)[i] = U1(4)[i] = p / (Gamma - 1); W(4)[i] = p;
            }
        }
    }

    /// <summary>Advances <paramref name="steps"/> time steps and says how long that took, timed by the threads themselves.</summary>
    public TimeSpan Step(int steps)
    {
        if (steps <= 0) return TimeSpan.Zero;
        long started = 0, ended = 0;
        _crew.Run(worker =>
        {
            var (from, to) = _crew.Share(worker, _rows);
            _crew.Meet(); if (worker == 0) started = Stopwatch.GetTimestamp();
            for (int s = 0; s < steps; s++)
            {
                for (int r = from; r < to; r++) Primitives(false, r);
                _crew.Meet();
                // The step's length from the fastest signal anywhere: a maximum, the same whatever the threads' order.
                if (worker == 0) { double max = 0; foreach (var v in _rowSpeed) if (v > max) max = v; _dt = Cfl / Math.Max(max, 1e-12); Time += _dt; }
                _crew.Meet();
                for (int r = from; r < to; r++) Advance(false, r);
                _crew.Meet();
                for (int r = from; r < to; r++) Primitives(true, r);
                _crew.Meet();
                for (int r = from; r < to; r++) Advance(true, r);
                _crew.Meet();
            }
            if (worker == 0) ended = Stopwatch.GetTimestamp();
            _crew.Coverage.Mark();
        });
        StepsDone += steps;
        return Stopwatch.GetElapsedTime(started, ended);
    }

    private void Primitives(bool second, int r)
    {
        switch (Width)
        {
            case LbmWidth.Avx512: Primitives<D8>(second, r); break;
            case LbmWidth.Avx2: Primitives<D4>(second, r); break;
            default: Primitives<D1>(second, r); break;
        }
    }

    private void Advance(bool second, int r)
    {
        switch (Width)
        {
            case LbmWidth.Avx512: Advance<D8>(second, r); break;
            case LbmWidth.Avx2: Advance<D4>(second, r); break;
            default: Advance<D1>(second, r); break;
        }
    }

    /// <summary>Density, velocity and pressure of one row from what is conserved; after the first stage's input, also the row's fastest signal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Primitives<T>(bool second, int r) where T : unmanaged, IReal<T>
    {
        nint row = At(0, r % Ny, r / Ny);
        double* r0 = second ? U1(0) : U(0), mx = second ? U1(1) : U(1), my = second ? U1(2) : U(2), mz = second ? U1(3) : U(3), en = second ? U1(4) : U(4);
        T one = T.Of(1), zero = T.Of(0), half = T.Of(0.5), g1 = T.Of(Gamma - 1), g = T.Of(Gamma), three = T.Of(3), max = T.Of(0);
        for (int x = 0; x < Nx; x += T.Width)
        {
            nint i = row + x;
            T rho = T.Load(r0 + i), inv = one / rho, u = T.Load(mx + i) * inv, v = T.Load(my + i) * inv, w = T.Load(mz + i) * inv;
            T p = g1 * (T.Load(en + i) - half * rho * (u * u + v * v + w * w));
            rho.Store(W(0) + i); u.Store(W(1) + i); v.Store(W(2) + i); w.Store(W(3) + i); p.Store(W(4) + i);
            if (second) continue;
            T speed = T.Abs(u) + T.Abs(v) + T.Abs(w) + three * T.Sqrt(g * p * inv);
            speed = T.Pick(T.Less(half, T.Load(Solid + i)), zero, speed);
            max = T.Pick(T.Less(max, speed), speed, max);
        }
        if (second) return;
        double* lanes = stackalloc double[8]; max.Store(lanes); double fastest = 0;
        for (int l = 0; l < T.Width; l++) if (lanes[l] > fastest) fastest = lanes[l];
        _rowSpeed[r] = fastest;
    }

    /// <summary>A face's two sides, or a flux: density, momentum or velocity along the face's normal and the two across it, pressure or energy.</summary>
    private readonly struct Five<T>(T r, T n, T a, T b, T p) where T : unmanaged, IReal<T>
    {
        public readonly T R = r, N = n, A = a, B = b, P = p;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Mirror<T>(in Five<T> q, out Five<T> mirrored) where T : unmanaged, IReal<T> => mirrored = new(q.R, T.Of(0) - q.N, q.A, q.B, q.P);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Pick<T>(T mask, in Five<T> whenSet, in Five<T> otherwise, out Five<T> picked) where T : unmanaged, IReal<T>
        => picked = new(T.Pick(mask, whenSet.R, otherwise.R), T.Pick(mask, whenSet.N, otherwise.N), T.Pick(mask, whenSet.A, otherwise.A), T.Pick(mask, whenSet.B, otherwise.B), T.Pick(mask, whenSet.P, otherwise.P));

    // The face states, the flux and each axis are methods of their own, never inlined: inlined into one, they outgrow the compiler's
    // budget, and it then calls every single vector operation (measured: five times slower).

    /// <summary>The state at a cell's face: the cell's own value plus <paramref name="side"/> (±½) of its limited slope.</summary>
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Face<T>(in Five<T> before, in Five<T> c, in Five<T> after, T side, out Five<T> face) where T : unmanaged, IReal<T>
        => face = new(c.R + side * T.Minmod(c.R - before.R, after.R - c.R), c.N + side * T.Minmod(c.N - before.N, after.N - c.N), c.A + side * T.Minmod(c.A - before.A, after.A - c.A),
                      c.B + side * T.Minmod(c.B - before.B, after.B - c.B), c.P + side * T.Minmod(c.P - before.P, after.P - c.P));

    /// <summary>The HLLC approximate Riemann solver: the flux of mass, momentum and energy across a face with <paramref name="l"/> behind it and <paramref name="q"/> ahead.</summary>
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Hllc<T>(in Five<T> l, in Five<T> q, out Five<T> flux) where T : unmanaged, IReal<T>
    {
        T zero = T.Of(0), half = T.Of(0.5), g = T.Of(Gamma), ig = T.Of(1 / (Gamma - 1));
        T cl = T.Sqrt(g * l.P / l.R), cr = T.Sqrt(g * q.P / q.R);
        T a = l.N - cl, b = q.N - cr, sl = T.Pick(T.Less(a, b), a, b);
        T c = l.N + cl, d = q.N + cr, sr = T.Pick(T.Less(c, d), d, c);
        T ml = l.R * (sl - l.N), mr = q.R * (sr - q.N);
        T star = (q.P - l.P + ml * l.N - mr * q.N) / (ml - mr);
        // The side of the contact the face is on, and whether it lies inside that side's wave.
        T left = T.Less(zero, star);
        Pick(left, l, q, out var k);
        T s = T.Pick(left, sl, sr), m = T.Pick(left, ml, mr), inside = T.Less(T.Pick(left, sl, zero - sr), zero);
        T energy = k.P * ig + half * k.R * (k.N * k.N + k.A * k.A + k.B * k.B);
        T mass = k.R * k.N, fn = mass * k.N + k.P, fa = mass * k.A, fb = mass * k.B, fe = k.N * (energy + k.P);
        T rs = m / (s - star);
        T es = rs * (energy / k.R + (star - k.N) * (star + k.P / m));
        flux = new(T.Pick(inside, mass + s * (rs - k.R), mass), T.Pick(inside, fn + s * (rs * star - mass), fn), T.Pick(inside, fa + s * (rs * k.A - k.R * k.A), fa),
                   T.Pick(inside, fb + s * (rs * k.B - k.R * k.B), fb), T.Pick(inside, fe + s * (es - energy), fe));
    }

    /// <summary>One axis' two faces of the cells at <paramref name="i"/>: their fluxes' difference is added to <paramref name="d"/> (mass, the
    /// three momenta, energy).</summary>
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private void Axis<T>(nint i, int axis, T* d) where T : unmanaged, IReal<T>
    {
        T half = T.Of(0.5), minus = T.Of(-0.5);
        nint o = axis == 0 ? 1 : axis == 1 ? _sx : (nint)_sx * _sy;
        int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3;
        Load<T>(i - 2 * o, axis, a1, a2, out var m2); Load<T>(i - o, axis, a1, a2, out var m1); Load<T>(i, axis, a1, a2, out var c);
        Load<T>(i + o, axis, a1, a2, out var p1); Load<T>(i + 2 * o, axis, a1, a2, out var p2);
        double* solid = Solid;
        T sm2 = T.Less(half, T.Load(solid + i - 2 * o)), sm1 = T.Less(half, T.Load(solid + i - o)), sp1 = T.Less(half, T.Load(solid + i + o)), sp2 = T.Less(half, T.Load(solid + i + 2 * o));
        Mirror(c, out var mirrored);
        Pick(sm1, mirrored, m1, out var before); Pick(sp1, mirrored, p1, out var after);
        // The face ahead: this cell's side and the next one's, or this one's mirrored where the next is solid.
        Face(before, c, after, half, out var near);
        Mirror(p1, out var mp1); Pick(sp2, mp1, p2, out var beyond);
        Face(c, p1, beyond, minus, out var next); Mirror(near, out var wall);
        Pick(sp1, wall, next, out var ahead);
        Hllc(near, ahead, out var high);
        // The face behind, the same way round: its two states are what the cell behind works out for its face ahead.
        Face(before, c, after, minus, out var here);
        Mirror(m1, out var mm1); Pick(sm2, mm1, m2, out var further);
        Face(further, m1, c, half, out var last); Mirror(here, out var backWall);
        Pick(sm1, backWall, last, out var behind);
        Hllc(behind, here, out var low);
        d[0] += low.R - high.R; d[1 + axis] += low.N - high.N; d[1 + a1] += low.A - high.A; d[1 + a2] += low.B - high.B; d[4] += low.P - high.P;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Advance<T>(bool second, int r) where T : unmanaged, IReal<T>
    {
        nint row = At(0, r % Ny, r / Ny);
        T half = T.Of(0.5), dt = T.Of(_dt);
        T* d = stackalloc T[5];
        for (int x = 0; x < Nx; x += T.Width)
        {
            nint i = row + x;
            for (int k = 0; k < 5; k++) d[k] = T.Of(0);
            Axis(i, 0, d); Axis(i, 1, d); Axis(i, 2, d);
            T solid = T.Less(half, T.Load(Solid + i));
            for (int k = 0; k < 5; k++) Store(U(k), U1(k), i, d[k], solid, dt, second);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Load<T>(nint i, int n, int a, int b, out Five<T> q) where T : unmanaged, IReal<T>
        => q = new(T.Load(W(0) + i), T.Load(W(1 + n) + i), T.Load(W(1 + a) + i), T.Load(W(1 + b) + i), T.Load(W(4) + i));

    /// <summary>The two stages of the time step (Heun): U1 = U + dt·L(U), then U = ½U + ½(U1 + dt·L(U1)). A solid cell keeps what it has.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Store<T>(double* u, double* u1, nint i, T change, T solid, T dt, bool second) where T : unmanaged, IReal<T>
    {
        T was = T.Load(u + i);
        if (!second) T.Pick(solid, was, was + dt * change).Store(u1 + i);
        else T.Pick(solid, was, T.Of(0.5) * (was + T.Load(u1 + i) + dt * change)).Store(u + i);
    }

    private (double Mass, double Energy, double MinDensity, double MinPressure, bool Finite) Totals()
    {
        var rows = new (double Mass, double Energy, double Density, double Pressure, bool Finite)[_rows];
        _crew.Run(worker =>
        {
            var (from, to) = _crew.Share(worker, _rows);
            for (int r = from; r < to; r++)
            {
                nint row = At(0, r % Ny, r / Ny); double mass = 0, energy = 0, low = double.MaxValue, lowP = double.MaxValue; bool finite = true;
                for (nint i = row; i < row + Nx; i++)
                {
                    if (Solid[i] != 0) continue;
                    double rho = U(0)[i], e = U(4)[i], mx = U(1)[i], my = U(2)[i], mz = U(3)[i], p = (Gamma - 1) * (e - 0.5 * (mx * mx + my * my + mz * mz) / rho);
                    if (!double.IsFinite(rho) || !double.IsFinite(p)) finite = false;
                    mass += rho; energy += e; low = Math.Min(low, rho); lowP = Math.Min(lowP, p);
                }
                rows[r] = (mass, energy, low, lowP, finite);
            }
        });
        return (rows.Sum(x => x.Mass), rows.Sum(x => x.Energy), rows.Min(x => x.Density), rows.Min(x => x.Pressure), rows.All(x => x.Finite));
    }

    /// <summary>What shows the run is physically sane. Only between steps.</summary>
    public BlastState Measure()
    {
        var t = Totals();
        return new((t.Mass - _mass0) / _mass0, (t.Energy - _energy0) / _energy0, t.MinDensity, t.MinPressure, t.Finite);
    }

    public double Density(int x, int y, int z) => U(0)[At(x, y, z)];
    /// <summary>The pressure as of the last step's second stage: near enough for the picture.</summary>
    public double Pressure(int x, int y, int z) => W(4)[At(x, y, z)];
    public bool IsSolid(int x, int y, int z) => Solid[At(x, y, z)] != 0;

    /// <summary>A hash of every bit of the gas, the same whatever the thread count and the vector width.</summary>
    public ulong Hash()
    {
        var rows = new ulong[_rows];
        _crew.Run(worker =>
        {
            var (from, to) = _crew.Share(worker, _rows);
            for (int r = from; r < to; r++)
            {
                ulong h = 14695981039346656037; nint row = At(0, r % Ny, r / Ny);
                for (int k = 0; k < 5; k++) { ulong* p = (ulong*)(U(k) + row); for (int x = 0; x < Nx; x++) h = (h ^ p[x]) * 1099511628211; }
                rows[r] = h;
            }
        });
        ulong all = 14695981039346656037; foreach (var h in rows) all = (all ^ h) * 1099511628211;
        return all;
    }

    public void Dispose() { if (_field == null) return; _crew?.Dispose(); FreshMemory.Free(_field); _field = null; }
}

/// <summary>A few doubles side by side (<see cref="ILane{T}"/>'s counterpart in double precision). Only plain IEEE operations and a compare
/// with a pick - no fused or min/max instructions, whose answers differ between widths - so every width gives the same bits.</summary>
internal unsafe interface IReal<T> where T : unmanaged, IReal<T>
{
    static abstract int Width { get; }
    static abstract T Load(double* p);
    static abstract T Of(double v);
    void Store(double* p);
    static abstract T operator +(T a, T b);
    static abstract T operator -(T a, T b);
    static abstract T operator *(T a, T b);
    static abstract T operator /(T a, T b);
    static abstract T Sqrt(T a);
    /// <summary>A mask of the lanes where a is less than b, for <see cref="Pick"/>.</summary>
    static abstract T Less(T a, T b);
    static abstract T Pick(T mask, T whenSet, T otherwise);
    static abstract T Abs(T a);
    /// <summary>The smaller of two slopes where they agree in sign, else +0: no new peaks, so density and pressure stay positive.</summary>
    static abstract T Minmod(T a, T b);
}

internal readonly unsafe struct D1(double v) : IReal<D1>
{
    private readonly double _v = v;
    public static int Width => 1;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D1 Load(double* p) => new(*p);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D1 Of(double v) => new(v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public void Store(double* p) => *p = _v;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D1 operator +(D1 a, D1 b) => new(a._v + b._v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D1 operator -(D1 a, D1 b) => new(a._v - b._v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D1 operator *(D1 a, D1 b) => new(a._v * b._v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D1 operator /(D1 a, D1 b) => new(a._v / b._v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D1 Sqrt(D1 a) => new(Math.Sqrt(a._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D1 Less(D1 a, D1 b) => new(a._v < b._v ? 1 : 0);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D1 Pick(D1 mask, D1 whenSet, D1 otherwise) => mask._v != 0 ? whenSet : otherwise;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D1 Abs(D1 a) => new(Math.Abs(a._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D1 Minmod(D1 a, D1 b) => new(a._v * b._v > 0 ? Math.Abs(a._v) < Math.Abs(b._v) ? a._v : b._v : 0);
}

internal readonly unsafe struct D4(Vector256<double> v) : IReal<D4>
{
    private readonly Vector256<double> _v = v;
    public static int Width => 4;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D4 Load(double* p) => new(Avx.LoadVector256(p));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D4 Of(double v) => new(Vector256.Create(v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public void Store(double* p) => Avx.Store(p, _v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D4 operator +(D4 a, D4 b) => new(Avx.Add(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D4 operator -(D4 a, D4 b) => new(Avx.Subtract(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D4 operator *(D4 a, D4 b) => new(Avx.Multiply(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D4 operator /(D4 a, D4 b) => new(Avx.Divide(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D4 Sqrt(D4 a) => new(Avx.Sqrt(a._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D4 Less(D4 a, D4 b) => new(Avx.CompareLessThan(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D4 Pick(D4 mask, D4 whenSet, D4 otherwise) => new(Avx.BlendVariable(otherwise._v, whenSet._v, mask._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D4 Abs(D4 a) => new(Vector256.Abs(a._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D4 Minmod(D4 a, D4 b)
        => new(Avx.And(Avx.CompareLessThan(Vector256<double>.Zero, Avx.Multiply(a._v, b._v)), Avx.BlendVariable(b._v, a._v, Avx.CompareLessThan(Vector256.Abs(a._v), Vector256.Abs(b._v)))));
}

internal readonly unsafe struct D8(Vector512<double> v) : IReal<D8>
{
    private readonly Vector512<double> _v = v;
    public static int Width => 8;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D8 Load(double* p) => new(Avx512F.LoadVector512(p));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D8 Of(double v) => new(Vector512.Create(v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public void Store(double* p) => Avx512F.Store(p, _v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D8 operator +(D8 a, D8 b) => new(Avx512F.Add(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D8 operator -(D8 a, D8 b) => new(Avx512F.Subtract(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D8 operator *(D8 a, D8 b) => new(Avx512F.Multiply(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D8 operator /(D8 a, D8 b) => new(Avx512F.Divide(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D8 Sqrt(D8 a) => new(Avx512F.Sqrt(a._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D8 Less(D8 a, D8 b) => new(Vector512.LessThan(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D8 Pick(D8 mask, D8 whenSet, D8 otherwise) => new(Vector512.ConditionalSelect(mask._v, whenSet._v, otherwise._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D8 Abs(D8 a) => new(Vector512.Abs(a._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static D8 Minmod(D8 a, D8 b)
        => new(Vector512.ConditionalSelect(Vector512.LessThan(Vector512<double>.Zero, Avx512F.Multiply(a._v, b._v)),
            Vector512.ConditionalSelect(Vector512.LessThan(Vector512.Abs(a._v), Vector512.Abs(b._v)), a._v, b._v), Vector512<double>.Zero));
}
