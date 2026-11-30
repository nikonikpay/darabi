using System.Diagnostics; using System.Runtime.CompilerServices; using System.Runtime.Intrinsics.X86;
namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>A flow to solve: the box's cells (periodic in all three directions), the relaxation rate, the wind's speed in cells a step, the
/// first <see cref="Fringe"/> cells along x that are reset to that wind every step (the tunnel's inlet; 0 for none), what is solid, and the
/// velocity each fluid cell starts with (null: the wind's). <see cref="Forced"/> cells are held at a velocity of their own, as a fan holds
/// the air in it (keeping their density), and <see cref="Smagorinsky"/> above 0 adds the Smagorinsky model of the eddies too small for the
/// grid (more work a cell, and what keeps a fast, turbulent flow stable).</summary>
public sealed record LbmSetup(int Nx, int Ny, int Nz, float Omega, float Inflow, int Fringe = 16,
    Func<int, int, int, bool>? Solid = null, Func<int, int, int, (float X, float Y, float Z)>? Start = null,
    Func<int, int, int, (float X, float Y, float Z)?>? Forced = null, float Smagorinsky = 0);

/// <param name="MassError">The mean change of density a cell since the start (it started at exactly 1 everywhere): only rounding should be in it.</param>
public readonly record struct LbmState(double MassError, double MaxSpeed, bool Finite);

/// <summary>
/// A lattice Boltzmann flow solver (D3Q19, one relaxation time, single precision): the kind of work a CFD program gives a processor - 19
/// numbers read and written for every cell at every time step, over a grid that is far larger than any cache. Two copies of the field,
/// one array per direction, each cell pulling from its neighbours; a solid cell sends back what reaches it.
///
/// Its threads (<see cref="PinnedCrew"/>) each keep the same rows of the grid for the whole run and meet after every step.
/// The numbers are kept as their difference from the resting fluid, which keeps single precision's rounding small.
/// </summary>
public sealed unsafe class LbmSolver : IDisposable
{
    public const int Directions = 19;
    private const int Pad = 16;            // floats between rows (it holds the two copies of the cells at the other end), and before the first
    private const int Skew = 112;          // floats between one direction's array and the next, so 19 streams do not fall on the same cache set
    private static readonly int[] Cx = [0, 1, -1, 0, 0, 0, 0, 1, -1, 1, -1, 1, -1, 1, -1, 0, 0, 0, 0],
                                  Cy = [0, 0, 0, 1, -1, 0, 0, 1, -1, -1, 1, 0, 0, 0, 0, 1, -1, 1, -1],
                                  Cz = [0, 0, 0, 0, 0, 1, -1, 0, 0, 0, 0, 1, -1, -1, 1, 1, -1, -1, 1];

    private readonly LbmSetup _setup;
    private readonly int _rows, _stride; private readonly nint _span;
    private float* _field; private byte* _solid; private readonly bool[] _rowSolid;
    private byte* _forced; private float* _push; private readonly bool[] _rowForced; private readonly bool _turbulent;
    private int _now;                      // which of the two copies holds the field

    private readonly PinnedCrew _crew;

    public int Nx => _setup.Nx;
    public int Ny => _setup.Ny;
    public int Nz => _setup.Nz;
    public float Inflow => _setup.Inflow;
    public long Cells => (long)Nx * Ny * Nz;
    public long StepsDone { get; private set; }
    public LbmWidth Width { get; }
    public int Threads => _crew.Count;
    /// <summary>How many of the threads Windows let pin to their processor.</summary>
    public int Pinned => _crew.Pinned;
    public CpuCoverage Coverage => _crew.Coverage;
    public PinnedCrew Crew => _crew;

    public static LbmWidth BestWidth => Avx512F.IsSupported ? LbmWidth.Avx512 : Avx2.IsSupported && Fma.IsSupported ? LbmWidth.Avx2 : LbmWidth.Scalar;

    public static IReadOnlyList<(ushort Group, ulong Mask)> AllProcessors() => PinnedCrew.AllProcessors();

    private static nint SpanOf(int nx, int ny, int nz) => ((nint)ny * nz * (nx + Pad) + 2 * Pad + Skew + 1023) / 1024 * 1024 + Skew;
    /// <summary>The memory a grid takes: two copies of 19 floats a cell and a byte of solid mask, with the padding.</summary>
    public static long Bytes(int nx, int ny, int nz) => 2L * Directions * SpanOf(nx, ny, nz) * sizeof(float) + ((long)ny * nz * (nx + Pad) + 2 * Pad);

    public LbmSolver(LbmSetup setup, IReadOnlyList<(ushort Group, ulong Mask)>? processors = null, LbmWidth? width = null)
    {
        if (setup.Nx < 16 || setup.Nx % 16 != 0 || setup.Ny < 2 || setup.Nz < 2) throw new ArgumentException("nx must be a multiple of 16, ny and nz at least 2.", nameof(setup));
        if (setup.Fringe % 16 != 0 || setup.Fringe < 0 || setup.Fringe >= setup.Nx) throw new ArgumentException("The fringe must be a multiple of 16 shorter than the box.", nameof(setup));
        Width = width ?? BestWidth;
        if (Width > BestWidth) throw new PlatformNotSupportedException($"This processor does not run {Width}.");
        _setup = setup;
        _rows = setup.Ny * setup.Nz; _stride = setup.Nx + Pad; _span = SpanOf(setup.Nx, setup.Ny, setup.Nz); _rowSolid = new bool[_rows]; _rowForced = new bool[_rows];
        _turbulent = setup.Smagorinsky > 0 || setup.Forced is not null;
        _field = (float*)FreshMemory.Allocate(2 * Directions * _span * sizeof(float));
        try
        {
            _solid = (byte*)FreshMemory.Allocate((nint)_rows * _stride + 2 * Pad);
            if (setup.Forced is not null) { _forced = (byte*)FreshMemory.Allocate((nint)_rows * _stride + 2 * Pad); _push = (float*)FreshMemory.Allocate(3 * _span * sizeof(float)); }
        }
        catch { Dispose(); throw; }
        _crew = new PinnedCrew(processors);
        try { _crew.Run(Initialise); } catch { Dispose(); throw; }
    }

    private (int From, int To) Rows(int worker) => _crew.Share(worker, _rows);
    private float* Array(int copy, int q) => _field + (copy * Directions + q) * _span + Pad;
    private nint Row(int r) => (nint)r * _stride;

    private void Initialise(int worker)
    {
        var (from, to) = Rows(worker); Span<float> eq = stackalloc float[Directions];
        for (int r = from; r < to; r++)
        {
            int y = r % Ny, z = r / Ny; byte* solid = _solid + Pad + Row(r); bool any = false;
            for (int x = 0; x < Nx; x++)
            {
                bool s = _setup.Solid?.Invoke(x, y, z) ?? false; solid[x] = s ? (byte)1 : (byte)0; any |= s;
                var u = s ? default : _setup.Start?.Invoke(x, y, z) ?? (_setup.Inflow, 0f, 0f);
                Equilibrium(0, u.X, u.Y, u.Z, eq);
                for (int q = 0; q < Directions; q++) { Array(0, q)[Row(r) + x] = eq[q]; Array(1, q)[Row(r) + x] = eq[q]; }
            }
            _rowSolid[r] = any;
            if (_forced != null)
                for (int x = 0; x < Nx; x++)
                {
                    if (solid[x] != 0 || _setup.Forced!(x, y, z) is not { } f) continue;
                    _forced[Pad + Row(r) + x] = 1; _rowForced[r] = true;
                    _push[Pad + Row(r) + x] = f.X; _push[_span + Pad + Row(r) + x] = f.Y; _push[2 * _span + Pad + Row(r) + x] = f.Z;
                }
            for (int q = 0; q < Directions; q++) { Ghosts(Array(0, q) + Row(r), Nx); Ghosts(Array(1, q) + Row(r), Nx); }
        }
    }

    /// <summary>The equilibrium's difference from the resting fluid, for a density of 1 + <paramref name="dr"/>.</summary>
    internal static void Equilibrium(float dr, float ux, float uy, float uz, Span<float> into)
    {
        float rho = 1 + dr, uu = 1.5f * (ux * ux + uy * uy + uz * uz);
        for (int q = 0; q < Directions; q++)
        {
            float w = q == 0 ? 1f / 3 : q < 7 ? 1f / 18 : 1f / 36, cu = Cx[q] * ux + Cy[q] * uy + Cz[q] * uz;
            into[q] = w * (dr + rho * (3 * cu + 4.5f * cu * cu - uu));
        }
    }

    /// <summary>The row's two end cells, copied just past the other end: that is the box's periodicity along x.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Ghosts(float* row, int nx) { row[-1] = row[nx - 1]; row[nx] = row[0]; }

    /// <summary>Steps the flow <paramref name="steps"/> times and says how long that took, timed by the threads themselves from their first
    /// meeting to their last (waking them is not in it).</summary>
    public TimeSpan Step(int steps)
    {
        if (steps <= 0) return TimeSpan.Zero;
        long started = 0, ended = 0; int first = _now;
        _crew.Run(worker =>
        {
            int src = 0;
            Action<int, int> part = (from, to) =>
            {
                for (int r = from; r < to; r++)
                    switch (Width)
                    {
                        case LbmWidth.Avx512: Advance<Lane16>(src, r); break;
                        case LbmWidth.Avx2: Advance<Lane8>(src, r); break;
                        default: Advance<Lane1>(src, r); break;
                    }
            };
            _crew.Meet(); if (worker == 0) started = Stopwatch.GetTimestamp();
            for (int s = 0; s < steps; s++)
            {
                // Each thread's own rows first (they are in its memory node), then those a slower thread has not reached.
                src = (first + s) & 1;
                _crew.Each(worker, _rows, part);
                _crew.Meet();
            }
            if (worker == 0) ended = Stopwatch.GetTimestamp();
            Coverage.Mark();   // after the timing: it is a write all threads share
        });
        _now = (first + steps) & 1; StepsDone += steps;
        return Stopwatch.GetElapsedTime(started, ended);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Advance<T>(int src, int r) where T : unmanaged, ILane<T>
    {
        int ny = Ny, nz = Nz, y = r % ny, z = r / ny;
        float** from = stackalloc float*[Directions]; float** to = stackalloc float*[Directions];
        for (int q = 0; q < Directions; q++)
        {
            int sy = y - Cy[q], sz = z - Cz[q];
            sy += sy < 0 ? ny : sy >= ny ? -ny : 0; sz += sz < 0 ? nz : sz >= nz ? -nz : 0;
            from[q] = Array(src, q) + Row(sy + ny * sz) - Cx[q];
            to[q] = Array(src ^ 1, q) + Row(r);
        }
        byte* solid = _rowSolid[r] ? _solid + Pad + Row(r) : null;
        if (_turbulent)
        {
            bool held = _rowForced[r];
            Turbulent<T>(from, to, solid, held ? _forced + Pad + Row(r) : null, held ? _push + Pad + Row(r) : null, _span, Nx, 1 / _setup.Omega, 18 * MathF.Sqrt(2) * _setup.Smagorinsky * _setup.Smagorinsky);
        }
        else {
        if (_setup.Fringe > 0) Collide<T>(from, to, solid, 0, _setup.Fringe, 1, true, _setup.Inflow);
        Collide<T>(from, to, solid, _setup.Fringe, Nx, _setup.Omega, false, 0);
        }
        for (int q = 0; q < Directions; q++) if (Cx[q] != 0) Ghosts(to[q], Nx);
    }

    /// <summary>The cells [x0, x1) of one row: pull the 19 numbers from the neighbours, find density and velocity, relax towards their
    /// equilibrium (in the inlet: take the equilibrium of the wind outright, keeping the cell's density), write.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Collide<T>(float** p, float** d, byte* solid, int x0, int x1, float omega, bool inlet, float wind) where T : unmanaged, ILane<T>
    {
        T one = T.Of(1), zero = T.Of(0), om = T.Of(omega), keep = T.Of(1 - omega), c15 = T.Of(1.5f), c45 = T.Of(4.5f), c3 = T.Of(3),
          w0 = T.Of(1f / 3), w1 = T.Of(1f / 18), w2 = T.Of(1f / 36), u0 = T.Of(wind);
        for (int x = x0; x < x1; x += T.Width)
        {
            T g0 = T.Load(p[0] + x), g1 = T.Load(p[1] + x), g2 = T.Load(p[2] + x), g3 = T.Load(p[3] + x), g4 = T.Load(p[4] + x), g5 = T.Load(p[5] + x), g6 = T.Load(p[6] + x),
              g7 = T.Load(p[7] + x), g8 = T.Load(p[8] + x), g9 = T.Load(p[9] + x), g10 = T.Load(p[10] + x), g11 = T.Load(p[11] + x), g12 = T.Load(p[12] + x), g13 = T.Load(p[13] + x),
              g14 = T.Load(p[14] + x), g15 = T.Load(p[15] + x), g16 = T.Load(p[16] + x), g17 = T.Load(p[17] + x), g18 = T.Load(p[18] + x);
            T dr = g0 + (g1 + g2) + (g3 + g4) + (g5 + g6) + (g7 + g8) + (g9 + g10) + (g11 + g12) + (g13 + g14) + (g15 + g16) + (g17 + g18);
            T rho = one + dr;
            T ux, uy, uz;
            if (inlet) { ux = u0; uy = zero; uz = zero; }
            else
            {
                T inv = one / rho;
                ux = ((g1 - g2) + (g7 - g8) + (g9 - g10) + (g11 - g12) + (g13 - g14)) * inv;
                uy = ((g3 - g4) + (g7 - g8) - (g9 - g10) + (g15 - g16) + (g17 - g18)) * inv;
                uz = ((g5 - g6) + (g11 - g12) - (g13 - g14) + (g15 - g16) - (g17 - g18)) * inv;
            }
            T baseline = dr - rho * (c15 * T.MulAdd(ux, ux, T.MulAdd(uy, uy, uz * uz))), r45 = rho * c45, r3 = rho * c3;
            T o0 = T.MulAdd(keep, g0, om * (w0 * baseline));
            T o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12, o13, o14, o15, o16, o17, o18;
            Pair(ux, w1, g1, g2, baseline, r45, r3, keep, om, out o1, out o2);
            Pair(uy, w1, g3, g4, baseline, r45, r3, keep, om, out o3, out o4);
            Pair(uz, w1, g5, g6, baseline, r45, r3, keep, om, out o5, out o6);
            Pair(ux + uy, w2, g7, g8, baseline, r45, r3, keep, om, out o7, out o8);
            Pair(ux - uy, w2, g9, g10, baseline, r45, r3, keep, om, out o9, out o10);
            Pair(ux + uz, w2, g11, g12, baseline, r45, r3, keep, om, out o11, out o12);
            Pair(ux - uz, w2, g13, g14, baseline, r45, r3, keep, om, out o13, out o14);
            Pair(uy + uz, w2, g15, g16, baseline, r45, r3, keep, om, out o15, out o16);
            Pair(uy - uz, w2, g17, g18, baseline, r45, r3, keep, om, out o17, out o18);
            if (solid != null)
            {
                // A solid cell sends each number back the way it came.
                T m = T.Mask(solid + x);
                o0 = T.Pick(m, g0, o0);
                o1 = T.Pick(m, g2, o1); o2 = T.Pick(m, g1, o2); o3 = T.Pick(m, g4, o3); o4 = T.Pick(m, g3, o4); o5 = T.Pick(m, g6, o5); o6 = T.Pick(m, g5, o6);
                o7 = T.Pick(m, g8, o7); o8 = T.Pick(m, g7, o8); o9 = T.Pick(m, g10, o9); o10 = T.Pick(m, g9, o10); o11 = T.Pick(m, g12, o11); o12 = T.Pick(m, g11, o12);
                o13 = T.Pick(m, g14, o13); o14 = T.Pick(m, g13, o14); o15 = T.Pick(m, g16, o15); o16 = T.Pick(m, g15, o16); o17 = T.Pick(m, g18, o17); o18 = T.Pick(m, g17, o18);
            }
            o0.Store(d[0] + x); o1.Store(d[1] + x); o2.Store(d[2] + x); o3.Store(d[3] + x); o4.Store(d[4] + x); o5.Store(d[5] + x); o6.Store(d[6] + x);
            o7.Store(d[7] + x); o8.Store(d[8] + x); o9.Store(d[9] + x); o10.Store(d[10] + x); o11.Store(d[11] + x); o12.Store(d[12] + x); o13.Store(d[13] + x);
            o14.Store(d[14] + x); o15.Store(d[15] + x); o16.Store(d[16] + x); o17.Store(d[17] + x); o18.Store(d[18] + x);
        }
    }

    /// <summary><see cref="Collide"/> with the eddy model and cells held at a velocity: all 19 equilibria first, what is left of the cell's
    /// numbers beyond them gives the stress the unresolved eddies carry, and that stress raises the viscosity there (Smagorinsky). A held
    /// cell takes the equilibrium of its velocity outright, keeping its density.</summary>
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Turbulent<T>(float** p, float** d, byte* solid, byte* held, float* push, nint span, int nx, float tau, float eddy) where T : unmanaged, ILane<T>
    {
        T one = T.Of(1), half = T.Of(0.5f), two = T.Of(2), c15 = T.Of(1.5f), c45 = T.Of(4.5f), c3 = T.Of(3), w0 = T.Of(1f / 3), w1 = T.Of(1f / 18), w2 = T.Of(1f / 36),
          t0 = T.Of(tau), t2 = T.Of(tau * tau), les = T.Of(eddy);
        T* g = stackalloc T[Directions]; T* n = stackalloc T[Directions];
        for (int x = 0; x < nx; x += T.Width)
        {
            for (int q = 0; q < Directions; q++) g[q] = T.Load(p[q] + x);
            T dr = g[0] + (g[1] + g[2]) + (g[3] + g[4]) + (g[5] + g[6]) + (g[7] + g[8]) + (g[9] + g[10]) + (g[11] + g[12]) + (g[13] + g[14]) + (g[15] + g[16]) + (g[17] + g[18]);
            T rho = one + dr, inv = one / rho;
            T ux = ((g[1] - g[2]) + (g[7] - g[8]) + (g[9] - g[10]) + (g[11] - g[12]) + (g[13] - g[14])) * inv;
            T uy = ((g[3] - g[4]) + (g[7] - g[8]) - (g[9] - g[10]) + (g[15] - g[16]) + (g[17] - g[18])) * inv;
            T uz = ((g[5] - g[6]) + (g[11] - g[12]) - (g[13] - g[14]) + (g[15] - g[16]) - (g[17] - g[18])) * inv;
            T fan = default;
            if (held != null)
            {
                fan = T.Mask(held + x);
                ux = T.Pick(fan, T.Load(push + x), ux); uy = T.Pick(fan, T.Load(push + span + x), uy); uz = T.Pick(fan, T.Load(push + 2 * span + x), uz);
            }
            T baseline = dr - rho * (c15 * T.MulAdd(ux, ux, T.MulAdd(uy, uy, uz * uz))), r45 = rho * c45, r3 = rho * c3;
            n[0] = g[0] - w0 * baseline;
            Beyond(ux, w1, g + 1, n + 1, baseline, r45, r3); Beyond(uy, w1, g + 3, n + 3, baseline, r45, r3); Beyond(uz, w1, g + 5, n + 5, baseline, r45, r3);
            Beyond(ux + uy, w2, g + 7, n + 7, baseline, r45, r3); Beyond(ux - uy, w2, g + 9, n + 9, baseline, r45, r3); Beyond(ux + uz, w2, g + 11, n + 11, baseline, r45, r3);
            Beyond(ux - uz, w2, g + 13, n + 13, baseline, r45, r3); Beyond(uy + uz, w2, g + 15, n + 15, baseline, r45, r3); Beyond(uy - uz, w2, g + 17, n + 17, baseline, r45, r3);
            T xy = n[7] + n[8] + n[9] + n[10], xz = n[11] + n[12] + n[13] + n[14], yz = n[15] + n[16] + n[17] + n[18];
            T pxx = n[1] + n[2] + xy + xz, pyy = n[3] + n[4] + xy + yz, pzz = n[5] + n[6] + xz + yz;
            T qxy = n[7] + n[8] - n[9] - n[10], qxz = n[11] + n[12] - n[13] - n[14], qyz = n[15] + n[16] - n[17] - n[18];
            T stress = T.Sqrt(pxx * pxx + pyy * pyy + pzz * pzz + two * (qxy * qxy + qxz * qxz + qyz * qyz));
            T om = one / (half * (t0 + T.Sqrt(t2 + les * stress * inv)));
            if (held != null) om = T.Pick(fan, one, om);
            for (int q = 0; q < Directions; q++) n[q] = g[q] - om * n[q];
            if (solid != null)
            {
                T m = T.Mask(solid + x);
                n[0] = T.Pick(m, g[0], n[0]);
                for (int q = 1; q < Directions; q += 2) { n[q] = T.Pick(m, g[q + 1], n[q]); n[q + 1] = T.Pick(m, g[q], n[q + 1]); }
            }
            for (int q = 0; q < Directions; q++) n[q].Store(d[q] + x);
        }
    }

    /// <summary>What two opposite directions hold beyond their equilibrium.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Beyond<T>(T cu, T w, T* g, T* n, T baseline, T r45, T r3) where T : unmanaged, ILane<T>
    {
        T even = w * T.MulAdd(r45, cu * cu, baseline), odd = w * (r3 * cu);
        n[0] = g[0] - (even + odd); n[1] = g[1] - (even - odd);
    }

    /// <summary>The two opposite directions together: they share the even part of the equilibrium and differ in the sign of the odd one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Pair<T>(T cu, T w, T ga, T gb, T baseline, T r45, T r3, T keep, T om, out T a, out T b) where T : unmanaged, ILane<T>
    {
        T even = w * T.MulAdd(r45, cu * cu, baseline), odd = w * (r3 * cu);
        a = T.MulAdd(keep, ga, om * (even + odd)); b = T.MulAdd(keep, gb, om * (even - odd));
    }

    /// <summary>What shows the run is physically sane: no cell holds anything but a finite number, the fastest fluid cell, and the mass.</summary>
    public LbmState Measure()
    {
        var mass = new double[Threads]; var speed = new double[Threads]; var bad = new bool[Threads];
        _crew.Run(worker =>
        {
            var (from, to) = Rows(worker); double sum = 0, max = 0; Span<float> g = stackalloc float[Directions];
            for (int r = from; r < to; r++)
                for (int x = 0; x < Nx; x++)
                {
                    double dr = 0; for (int q = 0; q < Directions; q++) { g[q] = Array(_now, q)[Row(r) + x]; dr += g[q]; }
                    if (!double.IsFinite(dr)) { bad[worker] = true; continue; }
                    sum += dr;
                    if (_solid[Pad + Row(r) + x] != 0) continue;
                    var u = Momentum(g); double rho = 1 + dr, v = Math.Sqrt(u.X * u.X + u.Y * u.Y + u.Z * u.Z) / rho;
                    if (v > max) max = v;
                }
            mass[worker] = sum; speed[worker] = max;
        });
        return new(mass.Sum() / Cells, speed.Max(), !bad.Contains(true));
    }

    private static (double X, double Y, double Z) Momentum(ReadOnlySpan<float> g)
        => (g[1] - g[2] + g[7] - g[8] + g[9] - g[10] + g[11] - g[12] + g[13] - g[14],
            g[3] - g[4] + g[7] - g[8] - g[9] + g[10] + g[15] - g[16] + g[17] - g[18],
            g[5] - g[6] + g[11] - g[12] - g[13] + g[14] + g[15] - g[16] - g[17] + g[18]);

    /// <summary>The velocity of one cell now. Only between steps.</summary>
    public (float X, float Y, float Z) Velocity(int x, int y, int z)
    {
        Span<float> g = stackalloc float[Directions]; nint at = Row(y + Ny * z) + x; float dr = 0;
        for (int q = 0; q < Directions; q++) { g[q] = Array(_now, q)[at]; dr += g[q]; }
        var u = Momentum(g); float rho = 1 + dr;
        return ((float)u.X / rho, (float)u.Y / rho, (float)u.Z / rho);
    }

    public bool IsSolid(int x, int y, int z) => _solid[Pad + Row(y + Ny * z) + x] != 0;

    /// <summary>A hash of every bit of the field. It does not depend on the thread count or the vector width, so two runs of the same steps
    /// that differ in it computed differently.</summary>
    public ulong Hash()
    {
        var rows = new ulong[_rows];
        _crew.Run(worker =>
        {
            var (from, to) = Rows(worker);
            for (int r = from; r < to; r++)
            {
                ulong h = 14695981039346656037;
                for (int q = 0; q < Directions; q++) { uint* p = (uint*)(Array(_now, q) + Row(r)); for (int x = 0; x < Nx; x++) h = (h ^ p[x]) * 1099511628211; }
                rows[r] = h;
            }
        });
        ulong all = 14695981039346656037; foreach (var h in rows) all = (all ^ h) * 1099511628211;
        return all;
    }

    public void Dispose()
    {
        if (_field == null) return;
        _crew?.Dispose(); FreshMemory.Free(_field); FreshMemory.Free(_solid); FreshMemory.Free(_forced); FreshMemory.Free(_push); _field = null; _solid = null; _forced = null; _push = null;
    }
}
