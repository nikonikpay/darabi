using System.Diagnostics; using System.Numerics; using System.Runtime.InteropServices; using Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>A plain gas explosion on an N x N x N grid, the textbook way (Stam's stable fluids with fire): fuel burns into heat and smoke, the burning gas expands,
/// hot gas rises; semi-Lagrangian advection, 40 Jacobi pressure iterations a step. Single precision, AVX2 at most, denormals flushed to zero.
/// The result does not depend on the number of threads.</summary>
sealed unsafe class Explosion : IDisposable
{
    private const int Jacobi = 40;
    private readonly int _n, _cells; private readonly PinnedCrew _crew; private readonly List<nint> _memory = [];
    private float* _u, _v, _w, _u2, _v2, _w2, _heat, _heat2, _fuel, _fuel2, _smoke, _smoke2, _p, _p2, _div;
    public long AdvectionTicks, PressureTicks, OtherTicks;

    public Explosion(int n, IReadOnlyList<(ushort, ulong)> processors)
    {
        _n = n; _cells = n * n * n; _crew = new PinnedCrew(processors);
        _u = New(); _v = New(); _w = New(); _u2 = New(); _v2 = New(); _w2 = New(); _heat = New(); _heat2 = New(); _fuel = New(); _fuel2 = New();
        _smoke = New(); _smoke2 = New(); _p = New(); _p2 = New(); _div = New();
    }

    private float* New()
    {
        var at = (float*)NativeMemory.AlignedAlloc((nuint)_cells * 4, 64); _memory.Add((nint)at);
        Slices((z0, z1) => NativeMemory.Clear(at + (long)z0 * _n * _n, (nuint)(z1 - z0) * (nuint)(_n * _n) * 4), edges: true);   // first written by the thread that will use it
        return at;
    }

    /// <summary>Runs <paramref name="work"/> over the z slices on the crew (the borders left out unless asked for); a thread done early takes the others' slices.</summary>
    private void Slices(Action<int, int> work, bool edges = false)
    {
        int from = edges ? 0 : 1, count = edges ? _n : _n - 2;
        _crew.Run(t => _crew.Each(t, count, (a, b) => work(a + from, b + from)));
    }

    /// <summary>One step is one job of the crew: its threads meet after each pass and never sleep between two of them.</summary>
    public void Step(int step, int steps)
    {
        bool charge = step < Math.Max(4, steps / 10);   // the charge feeds the fire for the first tenth, then the cloud only rises and rolls
        nint u = (nint)_u, v = (nint)_v, w = (nint)_w, u2 = (nint)_u2, v2 = (nint)_v2, w2 = (nint)_w2;
        _crew.Run(t =>
        {
            void Pass(Action<int, int> work) { _crew.Each(t, _n - 2, (a, b) => work(a + 1, b + 1)); _crew.Meet(); }
            long at = Stopwatch.GetTimestamp();
            void Time(ref long into) { if (t != 0) return; long now = Stopwatch.GetTimestamp(); into += now - at; at = now; }
            Pass((z0, z1) => Burn(z0, z1, charge)); Time(ref OtherTicks);
            Pass((z0, z1) => { Advect((float*)u2, (float*)u, (float*)u, (float*)v, (float*)w, z0, z1); Advect((float*)v2, (float*)v, (float*)u, (float*)v, (float*)w, z0, z1); Advect((float*)w2, (float*)w, (float*)u, (float*)v, (float*)w, z0, z1); });
            Time(ref AdvectionTicks);
            Pass((z0, z1) => Divergence((float*)u2, (float*)v2, (float*)w2, z0, z1));
            float* p = _p, next = _p2;
            for (int i = 0; i < Jacobi; i++) { nint from = (nint)p, to = (nint)next; Pass((z0, z1) => Relax((float*)from, (float*)to, z0, z1)); float* kept = p; p = next; next = kept; }
            Pass((z0, z1) => Project((float*)u2, (float*)v2, (float*)w2, z0, z1)); Time(ref PressureTicks);
            Pass((z0, z1) =>
            {
                Advect(_heat2, _heat, (float*)u2, (float*)v2, (float*)w2, z0, z1); Advect(_fuel2, _fuel, (float*)u2, (float*)v2, (float*)w2, z0, z1);
                Advect(_smoke2, _smoke, (float*)u2, (float*)v2, (float*)w2, z0, z1);
            });
            Time(ref AdvectionTicks);
        });
        Swap(ref _u, ref _u2); Swap(ref _v, ref _v2); Swap(ref _w, ref _w2);
        Swap(ref _heat, ref _heat2); Swap(ref _fuel, ref _fuel2); Swap(ref _smoke, ref _smoke2);
    }

    private static void Swap(ref float* a, ref float* b) { float* t = a; a = b; b = t; }

    private void Burn(int z0, int z1, bool charge)
    {
        int n = _n; float c = (n - 1) / 2f, cy = n * 0.22f, r = n * 0.10f;
        for (int z = z0; z < z1; z++)
            for (int y = 1; y < n - 1; y++)
                for (int x = 1; x < n - 1; x++)
                {
                    int i = x + n * (y + n * z);
                    if (charge && (x - c) * (x - c) + (y - cy) * (y - cy) + (z - c) * (z - c) < r * r)
                    {
                        // ragged, and the same on every run: a number made from the cell and its 4 x 4 x 4 block
                        float ragged = (uint)((x * 4 / n * 7 + y / 4 * 73856093) ^ (x / 4 * 19349663) ^ (z / 4 * 83492791)) % 1000 / 1000f;
                        _fuel[i] = 2 * ragged; if (ragged > 0.5f) _heat[i] = 1; _v[i] += 0.3f * ragged; _u[i] += (x - c) / r * ragged; _w[i] += (z - c) / r * ragged;
                    }
                    float burnt = _heat[i] > 0.2f ? _fuel[i] * 0.35f : 0;
                    _fuel[i] -= burnt;
                    _heat[i] = _heat[i] * 0.95f + burnt * 1.5f;
                    _smoke[i] = _smoke[i] * 0.997f + burnt * 0.6f;
                    _div[i] = burnt * 0.25f;   // the burning gas expands: kept until Divergence takes it away from what the pressure must cancel
                    _v[i] += 0.06f * _heat[i] - 0.015f * _smoke[i];
                }
    }

    private void Divergence(float* u, float* v, float* w, int z0, int z1)
    {
        int n = _n, s = n * n;
        for (int z = z0; z < z1; z++)
            for (int y = 1; y < n - 1; y++)
                for (int x = 1; x < n - 1; x++)
                {
                    int i = x + n * y + s * z;
                    _div[i] = 0.5f * (u[i + 1] - u[i - 1] + v[i + n] - v[i - n] + w[i + s] - w[i - s]) - _div[i];
                }
    }

    private void Relax(float* p, float* next, int z0, int z1)
    {
        int n = _n, s = n * n; var sixth = new Vector<float>(1f / 6);
        for (int z = z0; z < z1; z++)
            for (int y = 1; y < n - 1; y++)
            {
                int row = n * y + s * z, x = 1;
                for (; x + Vector<float>.Count <= n - 1; x += Vector<float>.Count)
                {
                    float* at = p + row + x;
                    ((Vector.Load(at - 1) + Vector.Load(at + 1) + Vector.Load(at - n) + Vector.Load(at + n) + Vector.Load(at - s) + Vector.Load(at + s) - Vector.Load(_div + row + x)) * sixth).Store(next + row + x);
                }
                for (; x < n - 1; x++) { int i = row + x; next[i] = (p[i - 1] + p[i + 1] + p[i - n] + p[i + n] + p[i - s] + p[i + s] - _div[i]) / 6; }
            }
    }

    private void Project(float* u, float* v, float* w, int z0, int z1)
    {
        int n = _n, s = n * n;
        for (int z = z0; z < z1; z++)
            for (int y = 1; y < n - 1; y++)
                for (int x = 1; x < n - 1; x++)
                {
                    int i = x + n * y + s * z;
                    u[i] -= 0.5f * (_p[i + 1] - _p[i - 1]); v[i] -= 0.5f * (_p[i + n] - _p[i - n]); w[i] -= 0.5f * (_p[i + s] - _p[i - s]);
                }
    }

    /// <summary>Each cell takes the value found where its gas was one step ago (trilinear).</summary>
    private void Advect(float* to, float* from, float* u, float* v, float* w, int z0, int z1)
    {
        int n = _n, s = n * n; float high = n - 1.5f;
        for (int z = z0; z < z1; z++)
            for (int y = 1; y < n - 1; y++)
                for (int x = 1; x < n - 1; x++)
                {
                    int i = x + n * y + s * z;
                    float px = Math.Clamp(x - u[i], 0.5f, high), py = Math.Clamp(y - v[i], 0.5f, high), pz = Math.Clamp(z - w[i], 0.5f, high);
                    int ix = (int)px, iy = (int)py, iz = (int)pz; float fx = px - ix, fy = py - iy, fz = pz - iz;
                    float* a = from + ix + n * iy + s * iz;
                    float low = (a[0] + (a[1] - a[0]) * fx) * (1 - fy) + (a[n] + (a[n + 1] - a[n]) * fx) * fy;
                    float up = (a[s] + (a[s + 1] - a[s]) * fx) * (1 - fy) + (a[s + n] + (a[s + n + 1] - a[s + n]) * fx) * fy;
                    to[i] = low + (up - low) * fz;
                }
    }

    /// <summary>One number made of every bit of the smoke, to see that every thread count computed the same explosion.</summary>
    public ulong Check()
    {
        ulong h = 14695981039346656037UL; var bits = (uint*)_smoke;
        for (int i = 0; i < _cells; i++) h = (h ^ bits[i]) * 1099511628211UL;
        return h;
    }

    /// <summary>A side view of the smoke and the fire as a BMP, to see that it is an explosion.</summary>
    public void Picture(string path)
    {
        int n = _n, rowBytes = (n * 3 + 3) / 4 * 4;
        using var file = new BinaryWriter(File.Create(path));
        file.Write((ushort)0x4D42); file.Write(54 + rowBytes * n); file.Write(0); file.Write(54); file.Write(40); file.Write(n); file.Write(n);
        file.Write((ushort)1); file.Write((ushort)24); file.Write(new byte[24]);
        var row = new byte[rowBytes];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float smoke = 0, fire = 0;   // fire: the hottest gas along the line of sight
                for (int z = 0; z < n; z++) { int i = x + n * (y + n * z); smoke += _smoke[i]; fire = Math.Max(fire, _heat[i]); }
                float a = 1 - MathF.Exp(-smoke * 12 / n), f = Math.Clamp(fire * 1.5f, 0, 1);
                float grey = 30 * (1 - a) + 150 * a;
                row[x * 3] = Byte(grey * (1 - f) + 40 * f); row[x * 3 + 1] = Byte(grey * (1 - f) + 170 * f * f + 40 * f); row[x * 3 + 2] = Byte(grey * (1 - f) + 255 * f);
            }
            file.Write(row);
        }
        static byte Byte(float v) => (byte)Math.Clamp(v, 0, 255);
    }

    public void Dispose()
    {
        _crew.Dispose();
        foreach (var at in _memory) NativeMemory.AlignedFree((void*)at);
    }
}
