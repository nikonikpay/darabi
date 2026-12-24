using System.Diagnostics; using System.Numerics; using System.Runtime.CompilerServices; using System.Runtime.Intrinsics;
namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>A hollow vessel for water: its shape seen from the front (x right, y up; <paramref name="Open"/> says which columns are hollow),
/// <paramref name="Depth"/> particle spacings deep, closed all round.</summary>
/// <param name="Full">The share of each part up to which its inlet pours.</param>
/// <param name="Gravity">Downward acceleration, in spacings and the solver's time units.</param>
/// <param name="Tilt">The vessel rocks about its middle, <paramref name="Tilt"/> radians each way, the right end rising first, once every
/// <paramref name="TiltPeriod"/> steps (0: it stands still). The water feels gravity turned the other way. The rocking's own
/// accelerations are left out: at the benchmark's pace they beat its weak gravity at the logo's ends, and water stood up under the
/// raised end's ceiling.</param>
/// <param name="Unfed">So many of the smallest parts have no inlet: they keep the water they start with.</param>
public sealed record WaterVessel(int Width, int Height, int Depth, Func<int, int, bool> Open, double Full = 0.97, float Gravity = 0.012f, float Tilt = 0, int TiltPeriod = 0, int Unfed = 0)
{
    /// <summary>An open tank instead (WaterTank.cs): the cells full of water at the start; nothing is poured in.</summary>
    public Func<int, int, int, bool>? Start { get; init; }
    /// <summary>The cells of the tank taken by a solid body.</summary>
    public Func<int, int, int, bool>? Solid { get; init; }
}

/// <summary>One separate hollow part of the vessel: how much it holds, where its inlet's sheet of water leaves (its upper left corner)
/// and whether it has an inlet.</summary>
public sealed record WaterPart(int Columns, int InletColumn, int InletRow, bool Fed = true);

/// <param name="Outside">Particles found outside the vessel or not finite: there must be none.</param>
public readonly record struct WaterState(int Particles, double Fill, double TopSpeed, double TopDensity, int Outside);

/// <summary>
/// Water filling a hollow shape, by smoothed particle hydrodynamics (weakly compressible, Wendland kernel, artificial viscosity): the
/// method simulation programs use for splashing, filling water. Every particle looks at every neighbour twice a step (density, then force),
/// some half a million particles at first in the benchmark and more as the water pours in from the upper left corner of each fed part,
/// so nearly all the work is arithmetic. Lengths are in particle spacings.
///
/// Each step the particles are sorted by cell with a stable counting sort, whose result does not depend on the thread count, and each
/// particle gathers from its neighbours in that order: the same bits whatever the thread count. The vector code is 256 bits wide on every
/// machine (in software where the processor has no AVX), with plain IEEE operations only.
/// </summary>
public sealed unsafe partial class WaterSolver : IDisposable
{
    private const float H = 1.3f, Support = 2 * H, InletSpeed = 1.6f, Sound = 16, Viscosity = 0.12f;
    private const float Dt = 0.25f * H / (Sound + InletSpeed);
    private const int Lanes = 8;
    private const int Sheet = 20;   // an inlet's sheet of water: its thickness at the corner, in spacings
    private static readonly float Alpha = 21f / (16 * MathF.PI * H * H * H);

    private readonly WaterVessel _v; private readonly PinnedCrew _crew;
    private readonly bool[] _open; private readonly int[] _partOf; private readonly int[] _held;
    private readonly int _cx, _cy, _cz, _capacity; private readonly int _injectEvery; private readonly float _rest;
    // The particles' state (sorted each step into the second set) and what a step works out for them.
    private float* _x, _y, _z, _u, _w, _s, _part, _x2, _y2, _z2, _u2, _w2, _s2, _part2, _rho, _p, _ax, _ay, _az;
    private float* _memory;
    private readonly int[] _cellOf, _cellStart; private readonly int[][] _histogram; private readonly long[] _rangeStart, _pairsBy;
    private readonly (int Low, int High)[] _span;   // the cells each thread's particles last fell in, [Low, High)
    private readonly int[][] _near;
    private int _count;
    private float _gx, _gy;   // this step's gravity as the turned vessel feels it
    private readonly bool[] _taken;   // the places by the inlets where a particle stands, by height, depth and part
    private readonly long[] _spent = new long[3];   // time in the sort, the forces, and the moving and the rest

    public IReadOnlyList<WaterPart> Parts { get; }
    public int Particles => _count;
    /// <summary>The particles the vessel holds when full.</summary>
    public int Capacity => _capacity;
    public long StepsDone { get; private set; }
    /// <summary>Neighbour pairs within reach counted over every step so far (each looked at for density; the work's measure).</summary>
    public long Pairs { get; private set; }
    /// <summary>Particle steps counted so far.</summary>
    public long ParticleSteps { get; private set; }
    public double Time => StepsDone * (double)Dt;
    public PinnedCrew Crew => _crew;
    public WaterVessel Vessel => _v;
    /// <summary>How far the vessel is turned now, in radians, anticlockwise seen from the front.</summary>
    public float Angle => _v.TiltPeriod > 0 ? _v.Tilt * MathF.Sin(MathF.Tau * (StepsDone % _v.TiltPeriod) / _v.TiltPeriod) : 0;
    public bool IsOpen(int x, int y) => (uint)x < _v.Width && (uint)y < _v.Height && _open[x + _v.Width * y];

    /// <param name="prefill">The share of each part already under water at the start.</param>
    public WaterSolver(WaterVessel vessel, double prefill = 0.35, IReadOnlyList<(ushort Group, ulong Mask)>? processors = null)
    {
        _v = vessel; int w = vessel.Width, h = vessel.Height, d = vessel.Depth;
        _open = new bool[w * h]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) _open[x + w * y] = vessel.Open(x, y);
        (_partOf, var parts) = Split(_open, w, h);
        var unfed = Enumerable.Range(0, parts.Count).OrderBy(i => parts[i].Columns).Take(vessel.Unfed).ToHashSet();
        Parts = [.. parts.Select((p, i) => p with { Fed = !unfed.Contains(i) })];
        _start = Cells(vessel.Start, w, h, d); _solid = Cells(vessel.Solid, w, h, d);
        _capacity = _start?.Count(c => c) ?? Parts.Sum(p => p.Columns) * d; _held = new int[Parts.Count]; _taken = new bool[h * d * Parts.Count];
        if (_capacity == 0) throw new ArgumentException("The vessel has no hollow part.", nameof(vessel));
        _injectEvery = Math.Max(1, (int)MathF.Round(1 / (InletSpeed * Dt)));   // a new layer each time the last one has moved a spacing
        _cx = (int)(w / Support) + 1; _cy = (int)(h / Support) + 1; _cz = (int)(d / Support) + 1;
        _rest = RestDensity();

        int room = _capacity + Lanes; nint stride = (room + 15) / 16 * 16 + 16;
        _memory = (float*)FreshMemory.Allocate(19 * stride * sizeof(float));
        float* Next(ref int k) => _memory + k++ * stride;
        int n = 0;
        _x = Next(ref n); _y = Next(ref n); _z = Next(ref n); _u = Next(ref n); _w = Next(ref n); _s = Next(ref n); _part = Next(ref n);
        _x2 = Next(ref n); _y2 = Next(ref n); _z2 = Next(ref n); _u2 = Next(ref n); _w2 = Next(ref n); _s2 = Next(ref n); _part2 = Next(ref n);
        _rho = Next(ref n); _p = Next(ref n); _ax = Next(ref n); _ay = Next(ref n); _az = Next(ref n);
        try { _crew = new PinnedCrew(processors, _start is not null); }
        catch { Dispose(); throw; }
        _cellOf = new int[room]; _cellStart = new int[_cx * _cy * _cz + 1];
        _histogram = [.. Enumerable.Range(0, _crew.Count).Select(_ => new int[_cx * _cy * _cz])];
        _rangeStart = new long[_crew.Count + 1]; _pairsBy = new long[_crew.Count]; _span = new (int, int)[_crew.Count];
        _near = [.. Enumerable.Range(0, _crew.Count).Select(_ => new int[_crew.Count])];
        // Each thread writes its share of the particles' memory first, so on several memory nodes it lies by the thread that works on it.
        _crew.Run(worker => { var (a, b) = _crew.Share(worker, (int)stride); for (int k = 0; k < 19; k++) new Span<float>(_memory + k * stride + a, b - a).Clear(); });
        if (_start is null) Fill(prefill); else FillTank();
    }

    /// <summary>The separate hollow parts (cells joined edge to edge) and each one's inlet: its upper left corner, the first column clear of
    /// the wall in every row the sheet leaves from, below the widest run in its top row.</summary>
    internal static (int[] PartOf, IReadOnlyList<WaterPart> Parts) Split(bool[] open, int w, int h)
    {
        var of = new int[w * h]; Array.Fill(of, -1); var parts = new List<WaterPart>(); var queue = new Stack<int>();
        for (int start = 0; start < open.Length; start++)
        {
            if (!open[start] || of[start] >= 0) continue;
            int id = parts.Count, columns = 0, top = 0; var cells = new List<int>(); queue.Push(start); of[start] = id;
            while (queue.Count > 0)
            {
                int c = queue.Pop(), x = c % w, y = c / w; cells.Add(c); columns++; top = Math.Max(top, y);
                void Take(int nx, int ny) { if ((uint)nx < w && (uint)ny < h && open[nx + w * ny] && of[nx + w * ny] < 0) { of[nx + w * ny] = id; queue.Push(nx + w * ny); } }
                Take(x - 1, y); Take(x + 1, y); Take(x, y - 1); Take(x, y + 1);
            }
            var row = cells.Where(c => c / w == top).Select(c => c % w).Order().ToList();
            int from = row[0], bestFrom = row[0], bestTo = row[0];
            for (int i = 0; i < row.Count; i++)
            {
                if (i > 0 && row[i] != row[i - 1] + 1) from = row[i];
                if (row[i] - from > bestTo - bestFrom) { bestFrom = from; bestTo = row[i]; }
            }
            int corner = 0;
            for (int y = top; y > top - Sheet && y >= 0; y--)
            {
                int x = (bestFrom + bestTo) / 2; if (of[x + w * y] != id) continue;
                while (x > 0 && open[x - 1 + w * y]) x--;
                corner = Math.Max(corner, x);
            }
            parts.Add(new(columns, corner, top));
        }
        return (of, parts);
    }

    private void Add(float x, float y, float z, float along, int part)
    {
        int i = _count++; _x[i] = x; _y[i] = y; _z[i] = z; _u[i] = along; _w[i] = 0; _s[i] = 0; _part[i] = part; _held[part]++;
    }

    private void Fill(double share)
    {
        for (int part = 0; part < Parts.Count; part++)
        {
            int target = (int)(Parts[part].Columns * _v.Depth * share);
            for (int y = 0; y < _v.Height && _held[part] < target; y++)
                for (int x = 0; x < _v.Width; x++)
                    if (_partOf[x + _v.Width * y] == part)
                        for (int z = 0; z < _v.Depth; z++) Add(x + 0.5f, y + 0.5f, z + 0.5f, 0, part);
        }
    }

    /// <summary>Marks the places by the inlets where a particle stands: none is poured onto one (water poured onto water was squeezed
    /// until it burst). Every thread marks its share; which thread marks a place changes nothing.</summary>
    private void Mark(int from, int to)
    {
        int h = _v.Height, d = _v.Depth;
        for (int i = from; i < to; i++)
        {
            int part = (int)_part[i]; var p = Parts[part];
            if (!(_x[i] < p.InletColumn + 1.25f && _y[i] > p.InletRow - 2 * Sheet)) continue;
            int at = (int)_y[i] + h * ((int)_z[i] + d * part);
            if ((uint)at < _taken.Length) _taken[at] = true;
        }
    }

    /// <summary>Each fed part's inlet pours as a waterfall does: a sheet about as wide as the vessel is deep leaves the part's upper left
    /// corner level, and gravity bends it down. Its thickness and edges ripple by formula; no particle is jostled out of its place (the
    /// water then flew apart into spray).</summary>
    private void Inject()
    {
        long layer = StepsDone / _injectEvery; int h = _v.Height, d = _v.Depth;
        float opened = MathF.Min(1, layer / 40f); opened = 0.25f + 0.75f * opened * opened * (3 - 2 * opened);   // the tap opens over the first layers
        for (int part = 0; part < Parts.Count; part++)
        {
            var p = Parts[part]; if (!p.Fed) continue;
            int full = (int)(p.Columns * d * _v.Full), x = p.InletColumn; float t = layer, k = part * 2.4f;
            float near = 1.5f + 1.2f * MathF.Sin(0.11f * t + k), far = 1.5f + 1.2f * MathF.Sin(0.083f * t + 2 * k);
            for (int z = (int)near; z < d - (int)far && _held[part] < full; z++)
            {
                // The sheet's top and underside ripple across its width and along the flow.
                float thick = Sheet * opened * (1 + 0.20f * MathF.Sin(0.43f * z + 0.17f * t + k) + 0.13f * MathF.Sin(1.07f * z - 0.29f * t + 2 * k) + 0.08f * MathF.Sin(0.071f * t));
                float top = 1.6f + 1.2f * MathF.Sin(0.31f * z + 0.13f * t + 3 * k) + 0.4f * MathF.Sin(0.9f * z - 0.37f * t);
                for (int j = (int)MathF.Max(0, top); j < top + thick && _held[part] < full; j++)
                {
                    int y = p.InletRow - j;
                    if (!IsOpen(x, y) || _partOf[x + _v.Width * y] != part || _taken[y + h * (z + d * part)]) continue;
                    Add(x + 0.5f, y + 0.5f, z + 0.5f, InletSpeed, part);
                }
            }
        }
    }

    /// <summary>The density the kernel gives particles on their starting lattice: the water at rest.</summary>
    private static float RestDensity()
    {
        float sum = 0;
        for (int z = -3; z <= 3; z++)
            for (int y = -3; y <= 3; y++)
                for (int x = -3; x <= 3; x++)
                {
                    float r = MathF.Sqrt(x * x + y * y + z * z);
                    if (r >= Support) continue;
                    float t = 1 - r / Support, t2 = t * t; sum += Alpha * t2 * t2 * (2 * r / H + 1);
                }
        return sum;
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
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"time solving: sorting particles {100 * _spent[0] / all:F0} %, density and forces {100 * _spent[1] / all:F0} %, moving and the rest {100 * _spent[2] / all:F0} %");
    }

    private void OneStep(int worker)
    {
        long mark = Stopwatch.GetTimestamp();
        void Lap(int part) { if (worker != 0) return; long now = Stopwatch.GetTimestamp(); _spent[part] += now - mark; mark = now; }
        bool pour = _start is null && StepsDone % _injectEvery == 0;
        if (pour)
        {
            if (worker == 0) Array.Clear(_taken);
            _crew.Meet();
            var (a, b) = _crew.Share(worker, _count); Mark(a, b);
            _crew.Meet();
        }
        if (worker == 0)
        {
            if (pour) Inject();
            float angle = Angle; _gx = -_v.Gravity * MathF.Sin(angle); _gy = -_v.Gravity * MathF.Cos(angle);
        }
        _crew.Meet();
        var (from, to) = _crew.Share(worker, _count);
        Sort(worker, from, to);
        Lap(0);
        _pairsBy[worker] = 0;
        _crew.Each(worker, _count, (a, b) => _pairsBy[worker] += Density(a, b));
        _crew.Meet();
        _crew.Each(worker, _count, Force);
        _crew.Meet();
        Lap(1);
        _crew.Each(worker, _count, _start is null ? Move : MoveInTank);
        _crew.Meet();
        if (worker == 0) { Pairs += _pairsBy.Sum(); ParticleSteps += _count; StepsDone++; }
        _crew.Meet();
        Lap(2);
    }

    private int CellOf(float x, float y, float z) => (int)(x / Support) + _cx * ((int)(y / Support) + _cy * (int)(z / Support));

    /// <summary>The counting sort by cell: counts per thread, offsets worked out cell by cell and thread by thread (so equal cells keep
    /// their order), then every particle copied to its place. The particles are still nearly in last step's order, so a thread's fall in a
    /// narrow run of cells, and only that run is cleared and summed: going through every cell for every thread cost more the more threads
    /// there were.</summary>
    private void Sort(int worker, int from, int to)
    {
        var mine = _histogram[worker]; var (was, until) = _span[worker]; System.Array.Clear(mine, was, until - was);
        int low = int.MaxValue, high = 0;
        for (int i = from; i < to; i++) { int c = CellOf(_x[i], _y[i], _z[i]); _cellOf[i] = c; mine[c]++; low = Math.Min(low, c); high = Math.Max(high, c + 1); }
        _span[worker] = (Math.Min(low, high), high);
        _crew.Meet();
        var (first, last) = _crew.Share(worker, _cx * _cy * _cz); long total = 0;
        // The threads whose particles reach into these cells, in the threads' own order.
        var near = _near[worker]; int n = 0;
        for (int t = 0; t < _crew.Count; t++) if (_span[t].Low < last && _span[t].High > first) near[n++] = t;
        for (int k = 0; k < n; k++)
        {
            var h = _histogram[near[k]]; var (a, b) = _span[near[k]];
            for (int c = Math.Max(first, a); c < Math.Min(last, b); c++) total += h[c];
        }
        _rangeStart[worker + 1] = total;
        _crew.Meet();
        if (worker == 0) { _rangeStart[0] = 0; for (int k = 1; k <= _crew.Count; k++) _rangeStart[k] += _rangeStart[k - 1]; _cellStart[^1] = _count; }
        _crew.Meet();
        long at = _rangeStart[worker];
        for (int c = first; c < last; c++)
        {
            _cellStart[c] = (int)at;
            for (int k = 0; k < n; k++)
            {
                int t = near[k]; if (c < _span[t].Low || c >= _span[t].High) continue;
                var h = _histogram[t]; int held = h[c]; h[c] = (int)at; at += held;
            }
        }
        _crew.Meet();
        for (int i = from; i < to; i++)
        {
            int j = mine[_cellOf[i]]++;
            _x2[j] = _x[i]; _y2[j] = _y[i]; _z2[j] = _z[i]; _u2[j] = _u[i]; _w2[j] = _w[i]; _s2[j] = _s[i]; _part2[j] = _part[i];
        }
        _crew.Meet();
        if (worker == 0)
        {
            Swap(ref _x, ref _x2); Swap(ref _y, ref _y2); Swap(ref _z, ref _z2); Swap(ref _u, ref _u2); Swap(ref _w, ref _w2); Swap(ref _s, ref _s2); Swap(ref _part, ref _part2);
        }
        _crew.Meet();
    }

    private static void Swap(ref float* a, ref float* b) { var t = a; a = b; b = t; }

    /// <summary>The 9 runs of sorted particles that can hold a neighbour of a particle at (x, y, z): three cells in a row along x each.</summary>
    private int Runs(float x, float y, float z, int* starts, int* ends)
    {
        int cx = (int)(x / Support), cy = (int)(y / Support), cz = (int)(z / Support), runs = 0;
        for (int k = Math.Max(0, cz - 1); k <= Math.Min(_cz - 1, cz + 1); k++)
            for (int j = Math.Max(0, cy - 1); j <= Math.Min(_cy - 1, cy + 1); j++)
            {
                int row = _cx * (j + _cy * k);
                int s = _cellStart[row + Math.Max(0, cx - 1)], e = _cellStart[row + Math.Min(_cx - 1, cx + 1) + 1];
                if (e > s) { starts[runs] = s; ends[runs] = e; runs++; }
            }
        return runs;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private long Density(int from, int to)
    {
        int* starts = stackalloc int[9]; int* ends = stackalloc int[9]; long pairs = 0;
        var lane = Vector256.Create(0, 1, 2, 3, 4, 5, 6, 7);
        var reach = Vector256.Create(Support * Support); var inverse = Vector256.Create(1 / Support); var q = Vector256.Create(2 / H); var one = Vector256<float>.One;
        float stiff = Sound * Sound * _rest / 7;
        for (int i = from; i < to; i++)
        {
            var xi = Vector256.Create(_x[i]); var yi = Vector256.Create(_y[i]); var zi = Vector256.Create(_z[i]); var sum = Vector256<float>.Zero;
            int runs = Runs(_x[i], _y[i], _z[i], starts, ends);
            for (int k = 0; k < runs; k++)
            {
                int end = ends[k];
                for (int j = starts[k]; j < end; j += Lanes)
                {
                    var dx = xi - Vector256.Load(_x + j); var dy = yi - Vector256.Load(_y + j); var dz = zi - Vector256.Load(_z + j);
                    var r2 = dx * dx + dy * dy + dz * dz;
                    var near = Vector256.LessThan(r2, reach) & Vector256.LessThan(lane, Vector256.Create(end - j)).AsSingle();
                    var r = Vector256.Sqrt(r2); var t = one - r * inverse; var t2 = t * t;
                    sum += Vector256.ConditionalSelect(near, t2 * t2 * (r * q + one), Vector256<float>.Zero);
                    pairs += BitOperations.PopCount(near.ExtractMostSignificantBits());
                }
            }
            float rho = Alpha * Vector256.Sum(sum), a = rho / _rest, a2 = a * a, a7 = a2 * a2 * a2 * a;
            _rho[i] = rho; _p[i] = Math.Max(0, stiff * (a7 - 1));
        }
        return pairs;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Force(int from, int to)
    {
        int* starts = stackalloc int[9]; int* ends = stackalloc int[9];
        var lane = Vector256.Create(0, 1, 2, 3, 4, 5, 6, 7);
        var reach = Vector256.Create(Support * Support); var inverse = Vector256.Create(1 / Support); var self = Vector256.Create(1e-8f); var one = Vector256<float>.One;
        var grad = Vector256.Create(5 * Alpha / (H * H)); var soften = Vector256.Create(0.01f * H * H); var visc = Vector256.Create(Viscosity * Sound * H); var two = Vector256.Create(2f);
        for (int i = from; i < to; i++)
        {
            var xi = Vector256.Create(_x[i]); var yi = Vector256.Create(_y[i]); var zi = Vector256.Create(_z[i]);
            var ui = Vector256.Create(_u[i]); var wi = Vector256.Create(_w[i]); var si = Vector256.Create(_s[i]);
            var pi = Vector256.Create(_p[i] / (_rho[i] * _rho[i])); var di = Vector256.Create(_rho[i]);
            var ax = Vector256<float>.Zero; var ay = Vector256<float>.Zero; var az = Vector256<float>.Zero;
            int runs = Runs(_x[i], _y[i], _z[i], starts, ends);
            for (int k = 0; k < runs; k++)
            {
                int end = ends[k];
                for (int j = starts[k]; j < end; j += Lanes)
                {
                    var dx = xi - Vector256.Load(_x + j); var dy = yi - Vector256.Load(_y + j); var dz = zi - Vector256.Load(_z + j);
                    var r2 = dx * dx + dy * dy + dz * dz;
                    var near = Vector256.LessThan(r2, reach) & Vector256.GreaterThan(r2, self) & Vector256.LessThan(lane, Vector256.Create(end - j)).AsSingle();
                    var r = Vector256.Sqrt(r2); var t = one - r * inverse;
                    var dj = Vector256.Load(_rho + j);
                    var approach = (ui - Vector256.Load(_u + j)) * dx + (wi - Vector256.Load(_w + j)) * dy + (si - Vector256.Load(_s + j)) * dz;
                    var drag = Vector256.ConditionalSelect(Vector256.LessThan(approach, Vector256<float>.Zero), Vector256<float>.Zero - visc * (approach / (r2 + soften)) * (two / (di + dj)), Vector256<float>.Zero);
                    var push = (pi + Vector256.Load(_p + j) / (dj * dj) + drag) * grad * t * t * t;
                    push = Vector256.ConditionalSelect(near, push, Vector256<float>.Zero);
                    ax += push * dx; ay += push * dy; az += push * dz;
                }
            }
            _ax[i] = Vector256.Sum(ax) + _gx; _ay[i] = Vector256.Sum(ay) + _gy; _az[i] = Vector256.Sum(az);
        }
    }

    private void Move(int from, int to)
    {
        const float Wall = 0.05f * Sound * Sound / H;
        float top = Sound * 0.5f, depth = _v.Depth;
        for (int i = from; i < to; i++)
        {
            float x = _x[i], y = _y[i], z = _z[i];
            // Walls push back on a particle closer to them than half a spacing.
            int cx = (int)x, cy = (int)y; float fx = x - cx, fy = y - cy, ax = _ax[i], ay = _ay[i], az = _az[i];
            if (fx < 0.5f && !IsOpen(cx - 1, cy)) ax += Wall * (0.5f - fx);
            if (fx > 0.5f && !IsOpen(cx + 1, cy)) ax -= Wall * (fx - 0.5f);
            if (fy < 0.5f && !IsOpen(cx, cy - 1)) ay += Wall * (0.5f - fy);
            if (fy > 0.5f && !IsOpen(cx, cy + 1)) ay -= Wall * (fy - 0.5f);
            if (z < 0.5f) az += Wall * (0.5f - z);
            if (z > depth - 0.5f) az -= Wall * (z - depth + 0.5f);
            float u = _u[i] + Dt * ax, w = _w[i] + Dt * ay, s = _s[i] + Dt * az;
            float speed = MathF.Sqrt(u * u + w * w + s * s);
            if (speed > top) { float k = top / speed; u *= k; w *= k; s *= k; }
            float nx = x + Dt * u, ny = y + Dt * w, nz = z + Dt * s;
            // Through a wall: the move along the axis that crossed it is undone, and the speed along it lost.
            if (!IsOpen((int)MathF.Floor(nx), (int)MathF.Floor(ny)))
            {
                if (IsOpen((int)MathF.Floor(nx), cy)) { ny = y; w = 0; }
                else if (IsOpen(cx, (int)MathF.Floor(ny))) { nx = x; u = 0; }
                else { nx = x; ny = y; u = 0; w = 0; }
            }
            if (nz < 0.01f) { nz = 0.01f; s = 0; } else if (nz > depth - 0.01f) { nz = depth - 0.01f; s = 0; }
            _x[i] = nx; _y[i] = ny; _z[i] = nz; _u[i] = u; _w[i] = w; _s[i] = s;
        }
    }

    public (float X, float Y, float Z, float Speed) Particle(int i) => (_x[i], _y[i], _z[i], MathF.Sqrt(_u[i] * _u[i] + _w[i] * _w[i] + _s[i] * _s[i]));

    /// <summary>Each particle's density over the water's at rest, for tools/CfdMeasure. Only between steps.</summary>
    internal float[] Densities() { var d = new float[_count]; for (int i = 0; i < _count; i++) d[i] = _rho[i] / _rest; return d; }

    /// <summary>What shows the water behaved. Only between steps.</summary>
    public WaterState Measure()
    {
        double fastest = 0, densest = 0; int outside = 0;
        for (int i = 0; i < _count; i++)
        {
            var p = Particle(i);
            if (!float.IsFinite(p.X + p.Y + p.Z + p.Speed) || !IsOpen((int)p.X, (int)p.Y) || p.Z < 0 || p.Z > _v.Depth || Blocked((int)p.X, (int)p.Y, (int)p.Z)) { outside++; continue; }
            fastest = Math.Max(fastest, p.Speed); if (StepsDone > 0) densest = Math.Max(densest, _rho[i] / _rest);
        }
        return new(_count, (double)_count / _capacity, fastest, densest, outside);
    }

    /// <summary>A hash of every bit of the particles, the same whatever the thread count.</summary>
    public ulong Hash()
    {
        ulong h = 14695981039346656037 ^ (ulong)_count;
        foreach (var a in new[] { (nint)_x, (nint)_y, (nint)_z, (nint)_u, (nint)_w, (nint)_s })
        { uint* p = (uint*)a; for (int i = 0; i < _count; i++) h = (h ^ p[i]) * 1099511628211; }
        return h;
    }

    public void Dispose() { if (_memory == null) return; _crew?.Dispose(); FreshMemory.Free(_memory); _memory = null; }
}
