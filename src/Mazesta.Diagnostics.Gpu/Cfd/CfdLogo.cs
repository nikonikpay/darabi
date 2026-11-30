using System.Numerics; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Scene;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// The Mazesta logo placed on a grid of cells, thin along x: the mesh seen from the front and filled into cells (the logo is a flat piece,
/// so its outline is its shape). The same placing puts the mesh itself in the live view.
/// </summary>
internal sealed class CfdLogo
{
    private readonly bool[] _front;   // z + nz·y: whether the logo covers that column along the wind
    private readonly int _nz;
    public Vector3[] Vertices { get; }
    public uint[] Indices { get; }
    /// <summary>The columns of cells the logo covers, seen along x.</summary>
    public int Covered { get; }
    /// <summary>Its lowest and highest corner in cells.</summary>
    public (Vector3 Low, Vector3 High) Bounds { get; }

    /// <summary>Whether the logo covers the column at height <paramref name="y"/> and place across <paramref name="z"/>.</summary>
    public bool Front(int y, int z) => _front[z + _nz * y];

    /// <param name="ny">The grid's cells up.</param>
    /// <param name="nz">The grid's cells across; the logo takes six tenths of whichever side binds, in the middle of both.</param>
    public CfdLogo(int ny, int nz)
    {
        var (mesh, indices) = ShamsehScene.ReadLogo(); int n = mesh.Length / 6;
        var low = new Vector3(float.MaxValue); var high = new Vector3(float.MinValue);
        for (int i = 0; i < n; i++) { var p = new Vector3(mesh[i * 6], mesh[i * 6 + 1], mesh[i * 6 + 2]); low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
        var size = high - low; var middle = (low + high) / 2;
        float scale = Math.Min(0.6f * ny / size.Y, 0.6f * nz / size.X);
        _nz = nz; float depth = Math.Max(3, (int)MathF.Round(size.Z * scale));
        Indices = indices; Vertices = new Vector3[n];
        // The logo's front (+z) looks towards -x, its right (+x) is towards +z.
        for (int i = 0; i < n; i++)
            Vertices[i] = new(depth * (high.Z - mesh[i * 6 + 2]) / Math.Max(1e-6f, size.Z), ny / 2f + (mesh[i * 6 + 1] - middle.Y) * scale, nz / 2f + (mesh[i * 6] - middle.X) * scale);
        Bounds = (new(0, ny / 2f - size.Y / 2 * scale, nz / 2f - size.X / 2 * scale), new(depth, ny / 2f + size.Y / 2 * scale, nz / 2f + size.X / 2 * scale));

        _front = new bool[ny * nz];
        for (int t = 0; t + 2 < indices.Length; t += 3)
        {
            Vector3 a = Vertices[indices[t]], b = Vertices[indices[t + 1]], c = Vertices[indices[t + 2]];
            float area = (b.Z - a.Z) * (c.Y - a.Y) - (b.Y - a.Y) * (c.Z - a.Z);
            if (MathF.Abs(area) < 1e-4f) continue;   // a side wall, seen edge on
            for (int y = Math.Max(0, (int)MathF.Min(a.Y, MathF.Min(b.Y, c.Y))); y <= Math.Min(ny - 1, (int)MathF.Max(a.Y, MathF.Max(b.Y, c.Y))); y++)
                for (int z = Math.Max(0, (int)MathF.Min(a.Z, MathF.Min(b.Z, c.Z))); z <= Math.Min(nz - 1, (int)MathF.Max(a.Z, MathF.Max(b.Z, c.Z))); z++)
                {
                    float pz = z + 0.5f, py = y + 0.5f;
                    float u = ((b.Z - pz) * (c.Y - py) - (b.Y - py) * (c.Z - pz)) / area, v = ((c.Z - pz) * (a.Y - py) - (c.Y - py) * (a.Z - pz)) / area;
                    if (u >= -1e-4f && v >= -1e-4f && u + v <= 1.0001f) _front[z + nz * y] = true;
                }
        }
        Covered = _front.Count(f => f);
    }

}
