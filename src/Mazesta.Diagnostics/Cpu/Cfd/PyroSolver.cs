using System.Diagnostics; using System.Numerics; using System.Runtime.CompilerServices;
namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>An explosion on the ground, in cells (x, z across, y up): the floor is solid, the sides and top are open air; a charge of fuel
/// at (<paramref name="X"/>, <paramref name="Y"/>, <paramref name="Z"/>) goes off at the start and again every <paramref name="Period"/>
/// steps in cleared air.</summary>
/// <param name="Scale">How many times finer the grid is than the one the constants were set on: lengths in cells, speeds and
/// accelerations grow with it, so a finer grid solves the same explosion in more detail.</param>
/// <param name="Detail">More debris flies and its young pieces burn, and finer eddies are added to the hot gas.</param>
/// <param name="Rocks">The burning rocks each charge throws (PyroRocks.cs); none by default.</param>
/// <param name="Fine">Cubic advection and a cache-blocked, over-relaxed pressure solve (PyroFine.cs); the width is then a multiple of 8 and the pressure sweeps of 4.</param>
/// <param name="RockDelay">The steps from a charge to its first rock; the others follow over the next <paramref name="RockSpread"/>.</param>
public sealed record PyroSetup(int Nx, int Ny, int Nz, float X, float Y, float Z, float Radius, int Period = 320, Func<int, int, int, bool>? Solid = null, int Pressure = 60, float Scale = 1, bool Detail = false, int Rocks = 0, int RockDelay = 0, int RockSpread = 1, bool Fine = false);

/// <param name="Residual">How much of the divergence the combustion does not ask for is left after the pressure solve, over what there was
/// before it (a root of the mean square), in the last step.</param>
public readonly record struct PyroState(double Residual, double TopSpeed, double LeastDensity, bool Finite);

/// <summary>
/// An explosion the way film-effects programs solve it (the model of Houdini's pyro solver and of Feldman, O'Brien and Arikan, "Animating
/// suspended particle explosions", 2003): an incompressible gas on a staggered grid, whose combustion releases heat, soot and gas. Fuel
/// hotter than its ignition point burns at a set rate; the gas it makes is a source in the pressure equation, which pushes everything
/// outward; hot gas rises, cools by radiating, and leaves soot behind; vorticity confinement and a little noise in the hot gas keep the
/// billows that the grid would smear; burning debris draws trails. Soot and dust are carried, never faded away, and weigh the gas down, so
/// the dust stays low while the fire climbs. Dust is taken up from the ground by the blast's front and by the wind over it (see
/// <c>Ground</c>). The blast wave itself is not solved: only where its front is, and the push it gives the gas on the ground. Each step:
/// advection (semi-Lagrangian, paths traced back by third-order Runge-Kutta, with the MacCormack correction, clamped, for the cells'
/// quantities), combustion and cooling, forces, then a fixed number of Jacobi
/// iterations of the pressure equation - the same work on every machine.
///
/// Every pass reads the previous one's values only and the threads meet between passes, so the result is the same bits on any number of
/// threads. The pressure, divergence and gradient loops are vectorised; the advection is not.
/// </summary>
public sealed unsafe partial class PyroSolver : IDisposable
{
    private const float Ignition = 0.18f, BurnRate = 0.045f, Heat = 5.6f, SootYield = 2.4f, Gas = 1.3f, Cooling = 0.001f;
    private const float Buoyancy = 0.03f, SootWeight = 0.007f, DustWeight = 0.008f, Confinement = 0.42f, Noise = 0.08f;
    // The ground (lengths and speeds per cell of the constants' own grid): the dust that can be taken up over a cell of it, how much a step's
    // wind above the threshold takes, the share the blast's front takes, how far the front is at step 20 in charge radii, how uneven it is,
    // and where it is too weak to matter (in box widths; its share of dust thins out towards there, so the ring has no hard edge).
    private const float Loose = 1.8f, Pickup = 0.008f, Threshold = 0.35f, Struck = 0.7f, FrontReach = 2.2f, FrontUneven = 0.45f, FrontEnd = 0.42f;
    private const float Charged = 1.6f;   // a charge's fuel at its heart
    private const int Eddies = 4;   // octaves of noise in the hot gas
    private const int MostDebris = 140;
    private int Debris => _s.Detail ? MostDebris : 56;
    private readonly float[] _loose;   // the dust still lying on the ground, a column of cells each

    private const int U = 0, V = 1, W = 2, T = 3, Fuel = 4, Soot = 5, Dust = 6, State = 7;
    private readonly PyroSetup _s; private readonly PinnedCrew _crew;
    private readonly int _px, _py, _rows; private readonly nint _span;
    private float* _memory;
    private readonly float*[] _a = new float*[State], _b = new float*[State], _c = new float*[State];   // state, advected, MacCormack's way back
    private float* _phi, _div, _p0, _p1, _wx, _wy, _wz, _wm, _solid, _inv, _fx, _fy, _fz;
    private readonly float*[] _w6 = new float*[6];
    private readonly double[] _before, _after; private readonly bool[] _plain;   // rows with no solid beside them
    private readonly double[] _heart;   // each row's hot gas: its weight (heat squared) and that times x, y and z
    private readonly long[] _spent = new long[3];   // time in the advection, the pressure, and the rest
    private readonly float[] _dp = new float[MostDebris * 3], _dv = new float[MostDebris * 3]; private readonly int[] _dl = new int[MostDebris];

    public int Nx => _s.Nx;
    public int Ny => _s.Ny;
    public int Nz => _s.Nz;
    public long Cells => (long)Nx * Ny * Nz;
    public long StepsDone { get; private set; }
    /// <summary>Steps since the last charge went off.</summary>
    public int Age => (int)(StepsDone % _s.Period);
    public PinnedCrew Crew => _crew;
    public int Iterations => _s.Pressure;
    private const int Arrays = 3 * State + 13 + 6, FineArrays = 2 * State + 2 + 13 + 6;
    private int Held => _s.Fine ? FineArrays : Arrays;
    public static long Bytes(int nx, int ny, int nz, bool fine = false) => (fine ? FineArrays : Arrays) * (long)SpanOf(nx, ny, nz) * sizeof(float);
    private static nint SpanOf(int nx, int ny, int nz) => ((nint)(nx + 2) * (ny + 2) * (nz + 2) + 8 + 1023) / 1024 * 1024 + 48;

    public PyroSolver(PyroSetup setup, IReadOnlyList<(ushort Group, ulong Mask)>? processors = null)
    {
        if (setup.Nx < 8 || setup.Ny < 8 || setup.Nz < 8 || setup.Pressure % 2 != 0) throw new ArgumentException("The box is at least 8 cells each way, the pressure iterations an even number.", nameof(setup));
        if (setup.Fine && (setup.Nx % 8 != 0 || setup.Pressure % Deep != 0)) throw new ArgumentException("The fine solver takes a width of whole vectors and whole blocks of sweeps.", nameof(setup));
        _s = setup; _px = setup.Nx + 2; _py = setup.Ny + 2; _rows = setup.Ny * setup.Nz; _span = SpanOf(setup.Nx, setup.Ny, setup.Nz);
        _before = new double[_rows]; _after = new double[_rows]; _plain = new bool[_rows]; _heart = new double[4 * _rows];
        _over = setup.Fine ? Factors(setup.Pressure) : []; _memory = (float*)FreshMemory.Allocate(Held * _span * sizeof(float));
        int n = 0; float* Next() => _memory + n++ * _span;
        for (int k = 0; k < State; k++) { _a[k] = Next(); _b[k] = Next(); if (!setup.Fine) _c[k] = Next(); }
        _phi = Next(); _div = Next(); _p0 = Next(); _p1 = Next(); _wx = Next(); _wy = Next(); _wz = Next(); _wm = Next(); _solid = Next(); _inv = Next(); _fx = Next(); _fy = Next(); _fz = Next();
        for (int k = 0; k < 6; k++) _w6[k] = Next();
        if (setup.Fine) { _q0 = Next(); _q1 = Next(); }
        _loose = new float[setup.Nx * setup.Nz];
        _desk = [];
        try { _crew = new PinnedCrew(processors, setup.Fine); if (setup.Fine) _desk = new nint[_crew.Count]; _crew.Run(Initialise); }
        catch { Dispose(); throw; }
        _stones = new Stone[setup.Rocks]; FindBody();
        Launch();
    }

    private nint At(int x, int y, int z) => x + 1 + (nint)_px * (y + 1 + (nint)_py * (z + 1));
    private bool IsFloorOrObstacle(int x, int y, int z) => y < 0 || (uint)x < Nx && (uint)y < Ny && (uint)z < Nz && (_s.Solid?.Invoke(x, y, z) ?? false);
    public bool IsSolid(int x, int y, int z) => _solid[At(x, y, z)] != 0;

    private void Initialise(int worker)
    {
        if (_s.Fine) _desk[worker] = (nint)FreshMemory.Allocate(2 * Wide * High * Far * sizeof(float));
        // The padded box, slab by slab; the sides and top outside it are open air (pressure 0), the floor and obstacles solid.
        var (from, to) = _crew.Share(worker, Nz + 2);
        for (int z = from - 1; z < to - 1; z++)
            for (int y = -1; y <= Ny; y++)
                for (int x = -1; x <= Nx; x++)
                {
                    nint i = At(x, y, z);
                    for (int k = 0; k < Held; k++) _memory[k * _span + i] = 0;
                    bool inside = (uint)x < Nx && (uint)y < Ny && (uint)z < Nz;
                    _solid[i] = IsFloorOrObstacle(x, y, z) ? 1 : 0;
                    if (!inside || _solid[i] != 0) continue;
                    int open = 0;
                    ReadOnlySpan<(int, int, int)> sides = [(-1, 0, 0), (1, 0, 0), (0, -1, 0), (0, 1, 0), (0, 0, -1), (0, 0, 1)];
                    for (int d = 0; d < 6; d++) { var (dx, dy, dz) = sides[d]; if (!IsFloorOrObstacle(x + dx, y + dy, z + dz)) { _w6[d][i] = 1; open++; } }
                    _inv[i] = open > 0 ? 1f / open : 0;
                }
        _crew.Meet();
        var (a, b) = _crew.Share(worker, _rows);
        for (int r = a; r < b; r++)
        {
            nint row = At(0, r % Ny, r / Ny); bool plain = true;
            for (int x = 0; x < Nx && plain; x++) for (int d = 0; d < 6; d++) plain &= _w6[d][row + x] != 0;
            _plain[r] = plain;
            Charge(r);
        }
    }

    /// <summary>A hash of a lattice point to [0, 1): the noise is the same on every machine and thread.</summary>
    private static float Rand(int x, int y, int z, int salt)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177 + salt * 1103515245);
        h = (h ^ h >> 13) * 1274126177u; h ^= h >> 16;
        return (h & 0xFFFFFF) / 16777216f;
    }

    private static float ValueNoise(float x, float y, float z, int salt)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y), iz = (int)MathF.Floor(z);
        float fx = x - ix, fy = y - iy, fz = z - iz;
        fx *= fx * (3 - 2 * fx); fy *= fy * (3 - 2 * fy); fz *= fz * (3 - 2 * fz);
        static float L(float a, float b, float t) => a + (b - a) * t;
        return L(L(L(Rand(ix, iy, iz, salt), Rand(ix + 1, iy, iz, salt), fx), L(Rand(ix, iy + 1, iz, salt), Rand(ix + 1, iy + 1, iz, salt), fx), fy),
                 L(L(Rand(ix, iy, iz + 1, salt), Rand(ix + 1, iy, iz + 1, salt), fx), L(Rand(ix, iy + 1, iz + 1, salt), Rand(ix + 1, iy + 1, iz + 1, salt), fx), fy), fz) - 0.5f;
    }

    /// <summary>One row as it is at the moment a charge goes off: still, clear air, a broken ball of fuel already alight at its heart, and
    /// the ground's dust lying untouched.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Charge(int r)
    {
        int y = r % Ny, z = r / Ny, blast = (int)(StepsDone / _s.Period);
        for (int x = 0; x < Nx; x++)
        {
            nint i = At(x, y, z);
            for (int k = 0; k < State; k++) _a[k][i] = 0;
            _p0[i] = 0; _phi[i] = 0;
            if (y == 0) _loose[x + Nx * z] = Loose * _s.Scale;
            if (_solid[i] != 0) continue;
            float dx = x + 0.5f - _s.X, dy = y + 0.5f - _s.Y, dz = z + 0.5f - _s.Z;
            float near = MathF.Sqrt(dx * dx + dy * dy + dz * dz) / (_s.Radius * Ragged(x, y, z, blast));
            if (near < 1) { _a[Fuel][i] = Charged - 0.5f * near; _a[T][i] = near < 0.65f ? 1.1f : 0; }
        }
    }

    /// <summary>How far a charge's surface reaches at a cell, torn by noise so the fireball does not stay a sphere.</summary>
    private float Ragged(int x, int y, int z, int salt)
    {
        float f = 1 / _s.Scale;
        return 1 + 0.9f * ValueNoise(x * 0.19f * f, y * 0.19f * f, z * 0.19f * f, 7 + salt) + 0.5f * ValueNoise(x * 0.43f * f, y * 0.43f * f, z * 0.43f * f, 11 + salt);
    }

    /// <summary>The burning pieces thrown out by a charge: each flies as a stone does and leaves dust where it has been.</summary>
    private void Launch()
    {
        int blast = (int)(StepsDone / _s.Period);
        for (int i = 0; i < Debris; i++)
        {
            float around = Rand(i, 1, blast, 3) * MathF.Tau, rise = 0.25f + 1.15f * Rand(i, 2, blast, 3), speed = (1.3f + 1.9f * Rand(i, 3, blast, 3)) * _s.Scale;
            _dp[3 * i] = _s.X; _dp[3 * i + 1] = _s.Y; _dp[3 * i + 2] = _s.Z;
            _dv[3 * i] = speed * MathF.Cos(rise) * MathF.Cos(around); _dv[3 * i + 1] = speed * MathF.Sin(rise); _dv[3 * i + 2] = speed * MathF.Cos(rise) * MathF.Sin(around);
            _dl[i] = 30 + (int)(60 * Rand(i, 4, blast, 3));
        }
        Load();
    }

    private void FlyDebris()
    {
        for (int i = 0; i < Debris; i++)
        {
            if (_dl[i] <= 0) continue;
            _dl[i]--;
            _dv[3 * i + 1] -= 0.035f * _s.Scale;
            for (int k = 0; k < 3; k++) { _dv[3 * i + k] *= 0.985f; }
            // Several puffs along the step's path, so the trail is a line, not beads.
            int puffs = (int)MathF.Ceiling(4 * _s.Scale);
            for (int part = 0; part < puffs; part++)
            {
                for (int k = 0; k < 3; k++) _dp[3 * i + k] += _dv[3 * i + k] / puffs;
                int x = (int)_dp[3 * i], y = (int)_dp[3 * i + 1], z = (int)_dp[3 * i + 2];
                if (x < 1 || y < 1 || z < 1 || x >= Nx - 1 || y >= Ny - 1 || z >= Nz - 1 || _solid[At(x, y, z)] != 0) { _dl[i] = 0; break; }
                nint at = At(x, y, z);
                float puff = MathF.Min(0.22f, _dl[i] * 0.004f);
                // Burning debris: a bright streak while the piece is young, thinning to smoke; else it trails dust.
                if (!_s.Detail) _a[Dust][at] += puff;
                else { _a[Soot][at] += 0.3f * puff; if (_dl[i] > 12) _a[T][at] = MathF.Max(_a[T][at], 1.15f); }
            }
        }
    }

    public TimeSpan Step(int steps)
    {
        if (steps <= 0) return TimeSpan.Zero;
        long started = 0, ended = 0;
        _crew.Run(worker =>
        {
            _crew.Meet(); if (worker == 0) started = Stopwatch.GetTimestamp();
            for (int s = 0; s < steps; s++) OneStep(worker);
            if (worker == 0) ended = Stopwatch.GetTimestamp();
            _crew.Coverage.Mark();
        });
        return Stopwatch.GetElapsedTime(started, ended);
    }

    /// <summary>Where the solving time went so far, by part, as thread 0 saw it.</summary>
    public string Shares()
    {
        double all = Math.Max(1, _spent.Sum());
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"time solving: advection {100 * _spent[0] / all:F0} %, pressure {100 * _spent[1] / all:F0} %, forces, burning and the rest {100 * _spent[2] / all:F0} %");
    }

    private void OneStep(int worker)
    {
        long mark = Stopwatch.GetTimestamp();
        void Lap(int part) { if (worker != 0) return; long now = Stopwatch.GetTimestamp(); _spent[part] += now - mark; mark = now; }
        void Pass(Action<int> row) { _crew.Each(worker, _rows, (from, to) => { for (int r = from; r < to; r++) row(r); }); _crew.Meet(); }
        if (StepsDone > 0 && Age == 0) { Pass(Charge); if (worker == 0) Launch(); _crew.Meet(); }
        Lap(2);
        // Advection, forward then back for the correction.
        if (_s.Fine) Pass(AdvectFine); else { Pass(AdvectForward); Pass(AdvectCorrect); }
        var carried = _s.Fine ? _b : _c;
        if (worker == 0) for (int k = 0; k < State; k++) { var t = _a[k]; _a[k] = carried[k]; carried[k] = t; }
        _crew.Meet();
        Lap(0);
        Pass(Burn);
        Pass(Curl);
        Pass(CellForces);
        Pass(Forces);
        Pass(Ground);
        Pass(r => Divergence(r, _before));
        Lap(2);
        if (_s.Fine) SolveFine(worker);
        else for (int it = 0; it < _s.Pressure; it++)
        {
            float* src = (it & 1) == 0 ? _p0 : _p1, dst = (it & 1) == 0 ? _p1 : _p0;
            nint from = (nint)src, to = (nint)dst;
            Pass(r => Jacobi(r, (float*)from, (float*)to));
        }
        Lap(1);
        Pass(Subtract);
        Pass(r => Divergence(r, _after));
        if (worker == 0) { FlyDebris(); FlyRocks(); StepsDone++; }
        _crew.Meet();
        Lap(2);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float Sample(float* f, float x, float y, float z)
    {
        // Coordinates in array space: (0, 0, 0) is the value stored at cell index (0, 0, 0).
        x = Math.Clamp(x, -1, Nx - 0.001f); y = Math.Clamp(y, -1, Ny - 0.001f); z = Math.Clamp(z, -1, Nz - 0.001f);
        int ix = (int)(x + 1) - 1, iy = (int)(y + 1) - 1, iz = (int)(z + 1) - 1;
        float fx = x - ix, fy = y - iy, fz = z - iz;
        float* p = f + At(ix, iy, iz); nint dy = _px, dz = (nint)_px * _py;
        float a = p[0] + (p[1] - p[0]) * fx, b = p[dy] + (p[dy + 1] - p[dy]) * fx, c = p[dz] + (p[dz + 1] - p[dz]) * fx, d = p[dz + dy] + (p[dz + dy + 1] - p[dz + dy]) * fx;
        float e = a + (b - a) * fy, g = c + (d - c) * fy;
        return e + (g - e) * fz;
    }

    /// <summary>The velocity at a point in cell space (cell (0,0,0) spans [0,1)³): each component from its own faces.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private (float U, float V, float W) Velocity(float x, float y, float z)
        => (Sample(_a[U], x, y - 0.5f, z - 0.5f), Sample(_a[V], x - 0.5f, y, z - 0.5f), Sample(_a[W], x - 0.5f, y - 0.5f, z));

    /// <summary>The way the flow moves a point over one step: how it came here (<paramref name="back"/> 1: it started that far behind)
    /// or where it goes next (-1: that far ahead), followed by third-order Runge-Kutta (Ralston's) so that swirls are not cut across.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private (float X, float Y, float Z) Path(float x, float y, float z, float back)
    {
        var a = Velocity(x, y, z); float h = 0.5f * back;
        var b = Velocity(x - h * a.U, y - h * a.V, z - h * a.W); h = 0.75f * back;
        var c = Velocity(x - h * b.U, y - h * b.V, z - h * b.W); const float k = 1f / 9;
        return (k * (2 * a.U + 3 * b.U + 4 * c.U), k * (2 * a.V + 3 * b.V + 4 * c.V), k * (2 * a.W + 3 * b.W + 4 * c.W));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void AdvectForward(int r)
    {
        int y = r % Ny, z = r / Ny;
        // The faces: each carries its own component back from where the flow at that face came from.
        for (int x = 0; x <= Nx; x++) { var u = Path(x, y + 0.5f, z + 0.5f, 1); _b[U][At(x, y, z)] = Sample(_a[U], x - u.X, y - u.Y, z - u.Z); }
        for (int x = 0; x < Nx; x++)
        {
            nint i = At(x, y, z);
            var v = Path(x + 0.5f, y, z + 0.5f, 1); _b[V][i] = Sample(_a[V], x - v.X, y - v.Y, z - v.Z);
            var w = Path(x + 0.5f, y + 0.5f, z, 1); _b[W][i] = Sample(_a[W], x - w.X, y - w.Y, z - w.Z);
            // The cell's own quantities share one point of departure.
            var c = Path(x + 0.5f, y + 0.5f, z + 0.5f, 1);
            for (int k = T; k < State; k++) _b[k][i] = Sample(_a[k], x - c.X, y - c.Y, z - c.Z);
        }
    }

    /// <summary>MacCormack for the cells' own quantities: the forward result carried back shows the error the pass made; half of it is
    /// taken off, and the value held within what surrounded its point of departure (so no new peaks appear). Velocity keeps the forward
    /// pass: corrected too, the flow lost the damping that holds the confinement in check and blew up.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void AdvectCorrect(int r)
    {
        int y = r % Ny, z = r / Ny; nint dy = _px, dz = (nint)_px * _py;
        for (int x = 0; x <= Nx; x++) { nint i = At(x, y, z); _c[U][i] = _b[U][i]; }
        for (int x = 0; x < Nx; x++)
        {
            nint i = At(x, y, z);
            _c[V][i] = _b[V][i]; _c[W][i] = _b[W][i];
            // The open top and far side have faces of their own beyond the last cell: they take the value beside them.
            if (y == Ny - 1) _c[V][i + dy] = _b[V][i];
            if (z == Nz - 1) _c[W][i + dz] = _b[W][i];
            // The cell's own quantities share one point of departure.
            var c = Path(x + 0.5f, y + 0.5f, z + 0.5f, 1); var on = Path(x + 0.5f, y + 0.5f, z + 0.5f, -1);
            float sx = Math.Clamp(x - c.X, -1, Nx - 1.001f), sy = Math.Clamp(y - c.Y, -1, Ny - 1.001f), sz = Math.Clamp(z - c.Z, -1, Nz - 1.001f);
            nint from = At((int)(sx + 1) - 1, (int)(sy + 1) - 1, (int)(sz + 1) - 1);
            // The forward result is sampled where the flow takes this cell next.
            for (int k = T; k < State; k++) Correct(k, i, from, x + on.X, y + on.Y, z + on.Z);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Correct(int k, nint i, nint from, float bx, float by, float bz)
    {
        nint dy = _px, dz = (nint)_px * _py;
        float* c = _a[k] + from; float ahead = _b[k][i], value = ahead + 0.5f * (_a[k][i] - Sample(_b[k], bx, by, bz));
        float low = MathF.Min(MathF.Min(MathF.Min(c[0], c[1]), MathF.Min(c[dy], c[dy + 1])), MathF.Min(MathF.Min(c[dz], c[dz + 1]), MathF.Min(c[dz + dy], c[dz + dy + 1])));
        float high = MathF.Max(MathF.Max(MathF.Max(c[0], c[1]), MathF.Max(c[dy], c[dy + 1])), MathF.Max(MathF.Max(c[dz], c[dz + 1]), MathF.Max(c[dz + dy], c[dz + dy + 1])));
        _c[k][i] = Math.Clamp(value, low, high);
    }

    /// <summary>Combustion, cooling and fading of one row; <c>phi</c> is the gas the burning asks the pressure to make room for.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Burn(int r)
    {
        int y = r % Ny, z = r / Ny; double weight = 0, wx = 0;
        for (int x = 0; x < Nx; x++)
        {
            nint i = At(x, y, z);
            if (_solid[i] != 0) { _a[T][i] = _a[Fuel][i] = _a[Soot][i] = _a[Dust][i] = 0; _phi[i] = 0; continue; }
            float t = _a[T][i], fuel = _a[Fuel][i], burn = t > Ignition ? MathF.Min(fuel, BurnRate * fuel + 0.004f) : 0;
            fuel -= burn; t += Heat * burn / (1 + 2 * t);
            float soot = _a[Soot][i] + SootYield * burn;
            // Radiation: the hotter, the faster it cools (the fourth power), with a little drift to the air's temperature.
            float t2 = t * t; t = MathF.Max(0, t - Cooling * t2 * t2 - 0.003f * t);
            _a[T][i] = t; _a[Fuel][i] = fuel; _a[Soot][i] = soot;
            _phi[i] = Gas * burn;
            if (t > 0.25f) { weight += t * t; wx += t * t * (x + 0.5); }
        }
        _heart[4 * r] = weight; _heart[4 * r + 1] = wx; _heart[4 * r + 2] = weight * (y + 0.5); _heart[4 * r + 3] = weight * (z + 0.5);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Curl(int r)
    {
        int y = r % Ny, z = r / Ny; nint dy = _px, dz = (nint)_px * _py;
        float* u = _a[U], v = _a[V], w = _a[W];
        for (int x = 0; x < Nx; x++)
        {
            nint i = At(x, y, z);
            // Central differences of the velocity at cell centres (the average of the two faces).
            float Uc(nint j) => 0.5f * (u[j] + u[j + 1]); float Vc(nint j) => 0.5f * (v[j] + v[j + dy]); float Wc(nint j) => 0.5f * (w[j] + w[j + dz]);
            bool edge = x == 0 || y == 0 || z == 0 || x == Nx - 1 || y == Ny - 1 || z == Nz - 1;
            float cx = edge ? 0 : 0.5f * (Wc(i + dy) - Wc(i - dy) - (Vc(i + dz) - Vc(i - dz)));
            float cy = edge ? 0 : 0.5f * (Uc(i + dz) - Uc(i - dz) - (Wc(i + 1) - Wc(i - 1)));
            float cz = edge ? 0 : 0.5f * (Vc(i + 1) - Vc(i - 1) - (Uc(i + dy) - Uc(i - dy)));
            _wx[i] = cx; _wy[i] = cy; _wz[i] = cz; _wm[i] = MathF.Sqrt(cx * cx + cy * cy + cz * cz);
        }
    }

    /// <summary>The force on each cell's centre: the swirl confinement gives back what the grid smears (Fedkiw, Stam and Jensen 2001), and
    /// noise breaks up the hot gas.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void CellForces(int r)
    {
        int y = r % Ny, z = r / Ny; nint dy = _px, dz = (nint)_px * _py; float t = StepsDone * 0.11f, q = 0.21f / _s.Scale;
        for (int x = 0; x < Nx; x++)
        {
            nint i = At(x, y, z); float fx = 0, fy = 0, fz = 0;
            if (x > 0 && y > 0 && z > 0 && x < Nx - 1 && y < Ny - 1 && z < Nz - 1)
            {
                float gx = 0.5f * (_wm[i + 1] - _wm[i - 1]), gy = 0.5f * (_wm[i + dy] - _wm[i - dy]), gz = 0.5f * (_wm[i + dz] - _wm[i - dz]);
                float len = MathF.Sqrt(gx * gx + gy * gy + gz * gz) + 1e-6f; gx /= len; gy /= len; gz /= len;
                fx = Confinement * (gy * _wz[i] - gz * _wy[i]); fy = Confinement * (gz * _wx[i] - gx * _wz[i]); fz = Confinement * (gx * _wy[i] - gy * _wx[i]);
                // Eddies finer than the swirl the grid keeps, in the hot gas only (in cold smoke they frayed it into haze): each octave
                // twice as fine, weaker and quicker to change than the one before.
                float hot = _a[T][i];
                if (hot > 0.05f && !_s.Fine)
                {
                    float k = Noise * _s.Scale * MathF.Min(1, hot), fine = q, drift = t;
                    for (int octave = 0; octave < (_s.Detail ? Eddies : 1); octave++, k *= 0.5f, fine *= 2.1f, drift *= 1.6f)
                    {
                        int salt = 31 + 36 * octave; float ex = x * fine, ey = y * fine - drift, ez = z * fine;
                        fx += k * ValueNoise(ex, ey, ez, salt); fy += k * ValueNoise(ex, ey, ez, salt + 16); fz += k * ValueNoise(ex, ey, ez, salt + 28);
                    }
                }
            }
            _fx[i] = fx; _fy[i] = fy; _fz[i] = fz;
        }
    }

    /// <summary>The cells' forces and the buoyancy put on the faces between them; faces of solids hold no flow.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Forces(int r)
    {
        int y = r % Ny, z = r / Ny; nint dy = _px, dz = (nint)_px * _py; float* u = _a[U], v = _a[V], w = _a[W], s = _solid;
        for (int x = 0; x <= Nx; x++)
        {
            nint i = At(x, y, z);
            // The face between cell x−1 and x.
            u[i] = s[i] != 0 || s[i - 1] != 0 ? 0 : u[i] + 0.5f * (_fx[i] + _fx[i - 1]);
            if (x == Nx) break;
            float lift = 0.5f * _s.Scale * (Buoyancy * (_a[T][i] + _a[T][i - dy]) - SootWeight * (_a[Soot][i] + _a[Soot][i - dy]) - DustWeight * (_a[Dust][i] + _a[Dust][i - dy]));
            v[i] = s[i] != 0 || s[i - dy] != 0 ? 0 : v[i] + lift + 0.5f * (_fy[i] + _fy[i - dy]);
            w[i] = s[i] != 0 || s[i - dz] != 0 ? 0 : w[i] + 0.5f * (_fz[i] + _fz[i - dz]);
            // The last faces along y and z.
            if (y == Ny - 1) v[i + dy] += 0.5f * _fy[i];
            if (z == Nz - 1) w[i + dz] += 0.5f * _fz[i];
        }
        Stir(y, z);
    }

    /// <summary>One row at the ground. The wind over a cell of it, where stronger than a threshold, takes up its loose dust. The blast
    /// wave is not solved on the grid; its front's radius follows Sedov and Taylor (as the time to the power 2/5), uneven round the charge,
    /// and as it passes it sets the gas on the ground moving outward at the speed behind a strong shock in air (5/6 of the front's own) and
    /// strikes more dust loose. The pressure solve then turns that push into the flow's own.</summary>
    private void Ground(int r)
    {
        int y = r % Ny, z = r / Ny; float k = _s.Scale; if (y >= 3 * k) return;
        float age = Age + 1, reach = FrontReach * _s.Radius * MathF.Pow(age / 20, 0.4f), before = FrontReach * _s.Radius * MathF.Pow((age - 1) / 20, 0.4f), behind = 5f / 6 * 0.4f * reach / age;
        float* u = _a[U], w = _a[W], dust = _a[Dust];
        if (y == 0)
            for (int x = 0; x < Nx; x++)
            {
                nint i = At(x, y, z); if (_solid[i] != 0) continue;
                float cu = 0.5f * (u[i] + u[i + 1]), cw = w[i], over = MathF.Sqrt(cu * cu + cw * cw) / k - Threshold;
                if (over <= 0) continue;
                float up = MathF.Min(_loose[x + Nx * z], Pickup * k * over); _loose[x + Nx * z] -= up; dust[i] += up;
            }
        float end = FrontEnd * Math.Min(Nx, Nz); if (reach > end) return;
        float struck = Struck * (1 - 0.85f * reach / end);
        int salt = 41 + (int)(StepsDone / _s.Period);
        for (int x = 0; x < Nx; x++)
        {
            nint i = At(x, y, z); if (_solid[i] != 0) continue;
            float dx = x + 0.5f - _s.X, dz = z + 0.5f - _s.Z, far = MathF.Sqrt(dx * dx + dz * dz);
            if (far < 1) continue;
            float ragged = 1 + FrontUneven * (ValueNoise(5 * dx / far, 0.5f, 5 * dz / far, salt) + 0.6f * ValueNoise(13 * dx / far, 2.5f, 13 * dz / far, salt + 1));
            if (far > reach * ragged || far < before * ragged - 2 * k) continue;
            float uneven = 1 + 0.7f * ValueNoise(x * 0.11f / k, y * 0.3f / k, z * 0.11f / k, salt);
            u[i] = behind * uneven * (x - _s.X) / MathF.Max(1, MathF.Sqrt((x - _s.X) * (x - _s.X) + dz * dz));
            w[i] = behind * uneven * (z - _s.Z) / MathF.Max(1, MathF.Sqrt(dx * dx + (z - _s.Z) * (z - _s.Z)));
            if (y == 0) { float up = MathF.Min(_loose[x + Nx * z], struck * _loose[x + Nx * z] * uneven); _loose[x + Nx * z] -= up; dust[i] += up; }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Divergence(int r, double[] squares)
    {
        int y = r % Ny, z = r / Ny; nint row = At(0, y, z), dy = _px, dz = (nint)_px * _py;
        float* u = _a[U], v = _a[V], w = _a[W]; int step = Vector<float>.Count, x = 0; double sum = 0;
        var s = Vector<float>.Zero;
        for (; x + step <= Nx; x += step)
        {
            nint i = row + x;
            var d = Load(u + i + 1) - Load(u + i) + Load(v + i + dy) - Load(v + i) + Load(w + i + dz) - Load(w + i) - Load(_phi + i);
            d *= Vector<float>.One - Load(_solid + i);
            Store(_div + i, d); s += d * d;
        }
        for (int l = 0; l < step; l++) sum += s[l];
        for (; x < Nx; x++)
        {
            nint i = row + x;
            float d = (u[i + 1] - u[i] + v[i + dy] - v[i] + w[i + dz] - w[i] - _phi[i]) * (1 - _solid[i]);
            _div[i] = d; sum += d * d;
        }
        squares[r] = sum;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] private static Vector<float> Load(float* p) => *(Vector<float>*)p;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] private static void Store(float* p, Vector<float> v) => *(Vector<float>*)p = v;

    /// <summary>One Jacobi sweep of ∇²p = divergence: a solid side contributes nothing and is not counted (no flow through it), open air
    /// outside holds pressure 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Jacobi(int r, float* src, float* dst)
    {
        int y = r % Ny, z = r / Ny; nint row = At(0, y, z), dy = _px, dz = (nint)_px * _py;
        float* l = _w6[0], rt = _w6[1], dn = _w6[2], up = _w6[3], bk = _w6[4], fr = _w6[5];
        int step = Vector<float>.Count, x = 0;
        if (_plain[r])
        {
            // No solid beside any cell of the row: all six weigh the same, and half as much memory is read.
            var sixth = new Vector<float>(1f / 6);
            for (; x + step <= Nx; x += step)
            {
                nint i = row + x;
                Store(dst + i, (Load(src + i - 1) + Load(src + i + 1) + Load(src + i - dy) + Load(src + i + dy) + Load(src + i - dz) + Load(src + i + dz) - Load(_div + i)) * sixth);
            }
        }
        for (; x + step <= Nx; x += step)
        {
            nint i = row + x;
            var sum = Load(l + i) * Load(src + i - 1) + Load(rt + i) * Load(src + i + 1) + Load(dn + i) * Load(src + i - dy) + Load(up + i) * Load(src + i + dy)
                    + Load(bk + i) * Load(src + i - dz) + Load(fr + i) * Load(src + i + dz);
            Store(dst + i, (sum - Load(_div + i)) * Load(_inv + i));
        }
        for (; x < Nx; x++)
        {
            nint i = row + x;
            dst[i] = (l[i] * src[i - 1] + rt[i] * src[i + 1] + dn[i] * src[i - dy] + up[i] * src[i + dy] + bk[i] * src[i - dz] + fr[i] * src[i + dz] - _div[i]) * _inv[i];
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Subtract(int r)
    {
        int y = r % Ny, z = r / Ny; nint row = At(0, y, z), dy = _px, dz = (nint)_px * _py;
        float* p = _p0, u = _a[U], v = _a[V], w = _a[W], s = _solid;
        for (int x = 0; x <= Nx; x++)
        {
            nint i = row + x;
            if (s[i] == 0 && s[i - 1] == 0) u[i] -= p[i] - p[i - 1];
            if (x == Nx) break;
            if (s[i] == 0 && s[i - dy] == 0) v[i] -= p[i] - p[i - dy];
            if (s[i] == 0 && s[i - dz] == 0) w[i] -= p[i] - p[i - dz];
            if (y == Ny - 1) v[i + dy] -= p[i + dy] - p[i];
            if (z == Nz - 1) w[i + dz] -= p[i + dz] - p[i];
        }
    }

    /// <summary>Soot, dust and temperature at a point in cell space, for the picture. Only between steps.</summary>
    public (float Soot, float Dust, float Heat) Gases(float x, float y, float z)
        => (Sample(_a[Soot], x - 0.5f, y - 0.5f, z - 0.5f), Sample(_a[Dust], x - 0.5f, y - 0.5f, z - 0.5f), Sample(_a[T], x - 0.5f, y - 0.5f, z - 0.5f));
    public float Smoke(int x, int y, int z) { nint i = At(x, y, z); return _a[Soot][i] + 0.7f * _a[Dust][i]; }
    public float Temperature(int x, int y, int z) => _a[T][At(x, y, z)];
    /// <summary>The gas's velocity at a point in cell space, in cells a step. Only between steps.</summary>
    public Vector3 Flow(Vector3 at) { var v = Velocity(at.X, at.Y, at.Z); return new(v.U, v.V, v.W); }

    /// <summary>What shows the run is physically sane. Only between steps.</summary>
    public PyroState Measure()
    {
        var speed = new double[_rows]; var low = new double[_rows]; var bad = new bool[_rows];
        _crew.Run(worker =>
        {
            var (from, to) = _crew.Share(worker, _rows);
            for (int r = from; r < to; r++)
            {
                nint row = At(0, r % Ny, r / Ny); double top = 0, least = 0;
                for (nint i = row; i < row + Nx; i++)
                {
                    float u = _a[U][i], v = _a[V][i], w = _a[W][i], t = _a[T][i], f = _a[Fuel][i], s = _a[Soot][i], d = _a[Dust][i];
                    if (!float.IsFinite(u + v + w + t + f + s + d)) bad[r] = true;
                    top = Math.Max(top, u * u + v * v + w * w); least = Math.Min(least, Math.Min(t, Math.Min(f, Math.Min(s, d))));
                }
                speed[r] = Math.Sqrt(top); low[r] = least;
            }
        });
        double before = Math.Sqrt(_before.Sum() / Cells), after = Math.Sqrt(_after.Sum() / Cells);
        bool rocks = _stones.All(s => float.IsFinite(s.P.X + s.P.Y + s.P.Z + s.V.X + s.V.Y + s.V.Z));
        return new(before > 1e-9 ? after / before : 0, speed.Max(), low.Min(), rocks && !bad.Contains(true));
    }

    /// <summary>A hash of every bit of the gas and the rocks, the same whatever the thread count.</summary>
    public ulong Hash()
    {
        var rows = new ulong[_rows];
        _crew.Run(worker =>
        {
            var (from, to) = _crew.Share(worker, _rows);
            for (int r = from; r < to; r++)
            {
                ulong h = 14695981039346656037; nint row = At(0, r % Ny, r / Ny);
                for (int k = 0; k < State; k++) { uint* p = (uint*)(_a[k] + row); for (int x = 0; x < Nx; x++) h = (h ^ p[x]) * 1099511628211; }
                rows[r] = h;
            }
        });
        ulong all = 14695981039346656037; foreach (var h in rows) all = (all ^ h) * 1099511628211;
        void Take(float v) => all = (all ^ BitConverter.SingleToUInt32Bits(v)) * 1099511628211;
        foreach (var s in _stones) { Take(s.P.X); Take(s.P.Y); Take(s.P.Z); Take(s.V.X); Take(s.V.Y); Take(s.V.Z); }
        return all;
    }

    public void Dispose() { if (_memory == null) return; _crew?.Dispose(); foreach (nint d in _desk) FreshMemory.Free((void*)d); FreshMemory.Free(_memory); _memory = null; }
}
