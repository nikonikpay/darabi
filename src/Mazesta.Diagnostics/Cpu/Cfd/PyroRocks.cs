using System.Numerics;
namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>A rock a charge threw: its place and speed in cells (and cells a step), its radius, how fiercely it still burns (1 to 0), how
/// far it has rolled round (for the picture) and whether it has left the box.</summary>
public readonly record struct Rock(Vector3 At, Vector3 Speed, float Radius, float Fire, float Turned, bool Gone);

/// <summary>
/// The rocks each charge throws (<see cref="PyroSetup.Rocks"/>), some steps after it, from the middle of its hot gas: rigid spheres under
/// gravity, pushed by the gas they fly through, that bounce off the ground, off solid bodies (the cells the gas flows round) and off one
/// another with their weight (the cube of the radius). The gas in and just round a rock is drawn to the rock's own speed before the
/// pressure solve, which pushes the rest out of its way and leaves a wake; a burning one leaves fire and soot behind. A few dozen of them
/// against millions of cells: they are moved by one thread between the gas's steps, and the gas reads them only, so the result is the
/// same bits on any number of threads. Beyond the box's sides they fly on with no gas to push or be pushed.
/// </summary>
public sealed unsafe partial class PyroSolver
{
    private const int Substeps = 6;
    // Larger rocks drew the smoke out into smooth tubes.
    private const float RockGravity = 0.035f, RockAir = 0.996f, Bounce = 0.4f, Resting = 0.2f, Wake = 1.8f, Hold = 0.45f, RockSize = 0.85f;
    private struct Stone { public Vector3 P, V; public float R, Turned; public int Burning, Life, Wait; public bool Gone; }
    private Stone[] _stones = [];
    private (int X0, int Y0, int Z0, int X1, int Y1, int Z1) _body = (int.MaxValue, int.MaxValue, int.MaxValue, -1, -1, -1);

    public int RockCount => _stones.Length;
    /// <summary>A rock as it is now; one not yet thrown counts as not there.</summary>
    public Rock RockAt(int i) { ref var s = ref _stones[i]; return new(s.P, s.V, s.R, s.Life > 0 ? (float)s.Burning / s.Life : 0, s.Turned, s.Gone || s.Wait > 0); }
    /// <summary>The collisions computed so far: with the ground, with a solid body, between two rocks.</summary>
    public (long Ground, long Body, long Rocks) Contacts { get; private set; }

    /// <summary>The smallest box of cells that holds every solid one, so that only rocks near it are tested against its cells.</summary>
    private void FindBody()
    {
        if (_s.Solid is null) return;
        for (int z = 0; z < Nz; z++) for (int y = 0; y < Ny; y++) for (int x = 0; x < Nx; x++)
            if (_solid[At(x, y, z)] != 0) _body = (Math.Min(_body.X0, x), Math.Min(_body.Y0, y), Math.Min(_body.Z0, z), Math.Max(_body.X1, x), Math.Max(_body.Y1, y), Math.Max(_body.Z1, z));
    }

    /// <summary>A new charge's rocks wait their turn.</summary>
    private void Load()
    {
        for (int i = 0; i < _stones.Length; i++) _stones[i] = new Stone { Wait = 1 + _s.RockDelay + (int)((long)i * 7 % _stones.Length * _s.RockSpread / _stones.Length) };
    }

    /// <summary>The middle of the hot gas, each row's share summed in the rows' order; the charge's place when nothing is hot.</summary>
    private Vector3 Heart()
    {
        double w = 0, x = 0, y = 0, z = 0;
        for (int r = 0; r < _rows; r++) { w += _heart[4 * r]; x += _heart[4 * r + 1]; y += _heart[4 * r + 2]; z += _heart[4 * r + 3]; }
        return w > 1e-6 ? new((float)(x / w), (float)(y / w), (float)(z / w)) : new(_s.X, _s.Y, _s.Z);
    }

    /// <summary>A rock starts within the hot gas, spread round its middle (the golden angle keeps them apart), flung outward and up.</summary>
    private void Throw(int i, Vector3 from, int blast)
    {
        float u = Rand(i, 5, blast, 9), around = i * 2.39996f + Rand(i, 6, blast, 9), rise = 0.15f + 1.2f * Rand(i, 7, blast, 9);
        var way = new Vector3(MathF.Cos(rise) * MathF.Cos(around), MathF.Sin(rise), MathF.Cos(rise) * MathF.Sin(around));
        float radius = _s.Scale * (1.6f + 2.6f * u * u) * RockSize;
        var at = from + way * (_s.Radius * (0.2f + 0.45f * Rand(i, 8, blast, 9)));
        at.Y = MathF.Max(at.Y, radius);
        int life = 90 + (int)(100 * Rand(i, 9, blast, 9));
        _stones[i] = new Stone { P = at, V = way * (_s.Scale * (1.2f + 1.7f * Rand(i, 10, blast, 9))), R = radius, Burning = life, Life = life };
    }

    private bool InBox(Vector3 p) => p.X >= 0 && p.X <= Nx && p.Y <= Ny && p.Z >= 0 && p.Z <= Nz;

    /// <summary>The gas of one row, in and just round each flying rock, drawn towards the rock's speed: wholly inside it, less and less out
    /// to <see cref="Wake"/> radii.</summary>
    private void Stir(int y, int z)
    {
        foreach (ref readonly var s in _stones.AsSpan())
        {
            if (s.Wait > 0 || s.Gone) continue;
            float reach = Wake * s.R;
            if (MathF.Abs(y + 0.5f - s.P.Y) > reach + 0.5f || MathF.Abs(z + 0.5f - s.P.Z) > reach + 0.5f) continue;
            for (int x = Math.Max(0, (int)(s.P.X - reach)); x <= Math.Min(Nx - 1, (int)(s.P.X + reach + 1)); x++)
            {
                nint i = At(x, y, z);
                Draw(U, i, i - 1, new(x, y + 0.5f, z + 0.5f), s.V.X, s);
                Draw(V, i, i - _px, new(x + 0.5f, y, z + 0.5f), s.V.Y, s);
                Draw(W, i, i - (nint)_px * _py, new(x + 0.5f, y + 0.5f, z), s.V.Z, s);
            }
        }
    }

    private void Draw(int k, nint i, nint beside, Vector3 face, float speed, in Stone s)
    {
        if (_solid[i] != 0 || _solid[beside] != 0) return;
        float near = (Wake * s.R - Vector3.Distance(face, s.P)) / ((Wake - 1) * s.R);
        if (near > 0) _a[k][i] += (speed - _a[k][i]) * Hold * MathF.Min(1, near);
    }

    private void FlyRocks()
    {
        const float h = 1f / Substeps;
        var (ground, body, pairs) = Contacts;
        var heart = _stones.Any(s => s.Wait == 1) ? Heart() : default;
        for (int i = 0; i < _stones.Length; i++)
        {
            ref var s = ref _stones[i];
            if (s.Wait > 0) { if (--s.Wait == 0) Throw(i, heart, (int)(StepsDone / _s.Period)); continue; }
            if (s.Gone || !InBox(s.P)) { if (!s.Gone) s.V *= RockAir; continue; }
            // The gas carries a rock along, a small one more than a large one.
            var gas = Velocity(s.P.X, s.P.Y, s.P.Z);
            s.V = (s.V + (new Vector3(gas.U, gas.V, gas.W) - s.V) * (0.03f * _s.Scale / s.R)) * RockAir;
        }
        for (int sub = 0; sub < Substeps; sub++)
        {
            for (int i = 0; i < _stones.Length; i++)
            {
                ref var s = ref _stones[i]; if (s.Gone || s.Wait > 0) continue;
                var before = s.P;
                s.V.Y -= RockGravity * _s.Scale * h; s.P += s.V * h; s.Turned += s.V.Length() * h / s.R;
                if (s.Burning > 0) Trail(before, s.P, s.R, (float)s.Burning / s.Life);
            }
            // Rock against rock: pushed apart and their closing speed turned round, the lighter one moved the more.
            for (int i = 0; i < _stones.Length; i++)
                for (int j = i + 1; j < _stones.Length; j++)
                {
                    ref var a = ref _stones[i]; ref var b = ref _stones[j];
                    if (a.Gone || b.Gone || a.Wait > 0 || b.Wait > 0) continue;
                    var d = b.P - a.P; float reach = a.R + b.R, far = d.LengthSquared();
                    if (far >= reach * reach) continue;
                    float dist = MathF.Sqrt(far); var n = dist > 1e-4f ? d / dist : Vector3.UnitY;
                    float ma = a.R * a.R * a.R, mb = b.R * b.R * b.R, share = mb / (ma + mb), overlap = reach - dist;
                    a.P -= n * (overlap * share); b.P += n * (overlap * (1 - share));
                    float closing = Vector3.Dot(b.V - a.V, n);
                    if (closing >= 0) continue;
                    var push = n * ((1 + Bounce) * closing);
                    a.V += push * share; b.V -= push * (1 - share); pairs++;
                }
            for (int i = 0; i < _stones.Length; i++)
            {
                ref var s = ref _stones[i]; if (s.Gone || s.Wait > 0) continue;
                if (HitBody(ref s)) body++;
                if (s.P.Y < s.R)
                {
                    s.P.Y = s.R;
                    // A fall bounces and scrapes; a rock lying on the ground only rolls to a stop.
                    if (s.V.Y < -Resting) { s.V.Y *= -Bounce; s.V.X *= 0.75f; s.V.Z *= 0.75f; ground++; }
                    else { s.V.Y = MathF.Max(0, s.V.Y); s.V.X *= 0.992f; s.V.Z *= 0.992f; }
                }
                // Far beyond the box there is nothing left to see of it.
                if (s.P.X < -Nx || s.P.X > 2 * Nx || s.P.Z < -Nz || s.P.Z > 2 * Nz || s.P.Y > 2 * Ny) s.Gone = true;
            }
        }
        for (int i = 0; i < _stones.Length; i++) if (_stones[i].Burning > 0 && _stones[i].Wait == 0) _stones[i].Burning--;
        Contacts = (ground, body, pairs);
    }

    /// <summary>A rock against the solid cells: at the nearest point of the nearest one, it is set back to its radius and bounces off.</summary>
    private bool HitBody(ref Stone s)
    {
        var p = s.P; float r = s.R;
        int x0 = Math.Max(_body.X0, (int)MathF.Floor(p.X - r)), x1 = Math.Min(_body.X1, (int)MathF.Floor(p.X + r));
        int y0 = Math.Max(_body.Y0, (int)MathF.Floor(p.Y - r)), y1 = Math.Min(_body.Y1, (int)MathF.Floor(p.Y + r));
        int z0 = Math.Max(_body.Z0, (int)MathF.Floor(p.Z - r)), z1 = Math.Min(_body.Z1, (int)MathF.Floor(p.Z + r));
        float best = r * r; var near = p; bool hit = false;
        for (int z = z0; z <= z1; z++)
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    if (_solid[At(x, y, z)] == 0) continue;
                    var q = Vector3.Clamp(p, new(x, y, z), new(x + 1, y + 1, z + 1)); float far = Vector3.DistanceSquared(p, q);
                    if (far < best) { best = far; near = q; hit = true; }
                }
        if (!hit) return false;
        // A centre inside a cell has no nearest side: it goes back the way it came.
        var n = best > 1e-6f ? (p - near) / MathF.Sqrt(best) : s.V.LengthSquared() > 1e-8f ? -Vector3.Normalize(s.V) : -Vector3.UnitY;
        s.P = near + n * r;
        float into = Vector3.Dot(s.V, n);
        if (into >= 0) return false;
        s.V -= n * ((1 + Bounce) * into); s.V *= 0.9f;
        return true;
    }

    /// <summary>The fire a burning rock leaves along its way: heat and soot in the cells round it, the fiercer the younger.</summary>
    private void Trail(Vector3 from, Vector3 to, float radius, float fire)
    {
        // A rock that has come to rest smokes no more: it went on filling the cloud with haze.
        float wide = MathF.Max(1, 0.5f * radius), heat = fire > 0.25f ? 0.55f + 0.7f * fire : 0, soot = (to - from).Length() * Substeps > 0.4f * _s.Scale ? 0.45f * fire : 0;
        int puffs = (int)((to - from).Length() / wide) + 1;
        for (int k = 1; k <= puffs; k++)
        {
            var c = Vector3.Lerp(from, to, (float)k / puffs);
            for (int z = Math.Max(0, (int)(c.Z - wide)); z <= Math.Min(Nz - 1, (int)(c.Z + wide)); z++)
                for (int y = Math.Max(0, (int)(c.Y - wide)); y <= Math.Min(Ny - 1, (int)(c.Y + wide)); y++)
                    for (int x = Math.Max(0, (int)(c.X - wide)); x <= Math.Min(Nx - 1, (int)(c.X + wide)); x++)
                    {
                        nint i = At(x, y, z);
                        if (_solid[i] != 0 || Vector3.DistanceSquared(c, new(x + 0.5f, y + 0.5f, z + 0.5f)) > wide * wide) continue;
                        // The most of what passed, not a sum: a rock lying still does not pile its heat up without end.
                        _a[T][i] = MathF.Max(_a[T][i], heat); _a[Soot][i] = MathF.Max(_a[Soot][i], soot);
                    }
        }
    }
}
