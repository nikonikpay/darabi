using System.Numerics;
namespace Mazesta.Diagnostics.Gpu.Render;

/// <summary>The scene's rays sent through Embree: the same meshes and placements as the trees of this class, the same answers to "what did the ray meet".</summary>
internal sealed unsafe partial class RenderScene
{
    private Embree.World? _world; private nint _topScene;
    /// <summary>How far a ray that passed through a pane, a leaf's gap or a lamp's own fitting starts again beyond it.</summary>
    private const float Step = 1e-4f;

    /// <summary>True when this scene sends its rays through Embree.</summary>
    public bool UsesEmbree => _world is not null;

    private void BuildEmbree()
    {
        var world = new Embree.World(); var scenes = new nint[_meshes.Length];
        // each mesh once, its triangles in the order its own tree holds them, so a hit's primitive is its slot
        for (int m = 0; m < _meshes.Length; m++)
        {
            var mesh = _meshes[m]; if (mesh is null || mesh.Tris.Length == 0) continue;
            int vc = mesh.Positions.Length, n = mesh.Tris.Length;
            var v = (float*)world.Allocate((vc + 1) * 16L); var ix = (uint*)world.Allocate(n * 12L + 16);
            for (int i = 0; i < vc; i++) { v[i * 4] = mesh.Positions[i].X; v[i * 4 + 1] = mesh.Positions[i].Y; v[i * 4 + 2] = mesh.Positions[i].Z; }
            for (int k = 0; k < n; k++) { int p = mesh.Prim[k] * 3; ix[k * 3] = mesh.Indices[p]; ix[k * 3 + 1] = mesh.Indices[p + 1]; ix[k * 3 + 2] = mesh.Indices[p + 2]; }
            scenes[m] = world.Mesh(v, vc, ix, n);
        }
        var placed = new nint[_placed.Length]; var xfm = new float[12 * _placed.Length];
        for (int i = 0; i < _placed.Length; i++)
        {
            ref readonly var p = ref _placed[i]; placed[i] = scenes[p.Mesh];
            int o = 12 * i; xfm[o] = p.C0.X; xfm[o + 1] = p.C0.Y; xfm[o + 2] = p.C0.Z; xfm[o + 3] = p.C1.X; xfm[o + 4] = p.C1.Y; xfm[o + 5] = p.C1.Z;
            xfm[o + 6] = p.C2.X; xfm[o + 7] = p.C2.Y; xfm[o + 8] = p.C2.Z; xfm[o + 9] = p.At.X; xfm[o + 10] = p.At.Y; xfm[o + 11] = p.At.Z;
        }
        _topScene = world.Instances(placed, xfm); _world = world;
    }

    /// <summary>The same question as <see cref="Trace"/>, answered by Embree: its nearest hit, and where that is not what stops the ray (a stained pane or water a shadow
    /// ray goes through, a cut-out leaf where its picture is clear, a lamp's own fitting) the ray starts again just beyond it, so the tint of every pane in front of the
    /// first thing that stops light is counted.</summary>
    private bool TraceEmbree(Vector3 origin, Vector3 dir, float tMax, int kind, out RayHit hit)
    {
        hit = new RayHit { T = tMax, Instance = -1, Tint = Vector3.One };
        byte* raw = stackalloc byte[96 + 16]; var rh = (Embree.RayHit*)(((nint)raw + 15) & ~(nint)15);
        float from = TMin, far = tMax >= float.MaxValue ? float.PositiveInfinity : tMax;
        for (int again = 0; again < 256; again++)
        {
            *rh = default; rh->OrgX = origin.X; rh->OrgY = origin.Y; rh->OrgZ = origin.Z; rh->DirX = dir.X; rh->DirY = dir.Y; rh->DirZ = dir.Z;
            rh->TNear = from; rh->TFar = far; rh->Mask = uint.MaxValue; rh->GeomId = Embree.InvalidId; rh->InstId = Embree.InvalidId;
            Embree.World.Intersect(_topScene, rh);
            if (rh->GeomId == Embree.InvalidId || rh->InstId == Embree.InvalidId) return false;
            int instance = (int)rh->InstId, slot = (int)rh->PrimId; float t = rh->TFar;
            ref readonly var p = ref _placed[instance]; var mesh = _meshes[p.Mesh]!; int prim = mesh.Prim[slot];
            if (kind == LampShadow && p.Fitting) { from = t + Step; continue; }
            byte flags = mesh.Flags[slot];
            if (kind != Nearest && (flags & PassesLight) != 0) { if ((flags & Stains) != 0) hit.Tint *= _stain[mesh.Material[prim]]; from = t + Step; continue; }
            if ((flags & AlphaTest) != 0 && !Opaque(mesh, prim, rh->U, rh->V)) { from = t + Step; continue; }
            hit.T = t; hit.U = rh->U; hit.V = rh->V; hit.Prim = prim; hit.Slot = slot; hit.Instance = instance;
            return true;
        }
        return false;
    }

    public void Dispose() { _world?.Dispose(); _world = null; }
}
