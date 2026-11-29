using System.Numerics;
namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>A solid box of the case, [Min, Max) in cells, and the colour the picture gives it.</summary>
public sealed record CasePart(string Name, Vector3 Min, Vector3 Max, uint Colour)
{
    public bool Holds(int x, int y, int z) => x >= Min.X && x < Max.X && y >= Min.Y && y < Max.Y && z >= Min.Z && z < Max.Z;
}

/// <summary>A fan: its centre, the axis it blows along (0 x, 1 y, 2 z), which way (+1 or −1), its blades' radius, and whether it is one of
/// the case's own (in a wall, with a hole there) and takes air in.</summary>
public sealed record CaseFan(Vector3 Centre, int Axis, int Way, float Radius, bool InWall, bool Intake);

/// <summary>
/// A tower PC seen through its side glass, as air flows through it: three intake fans in the front, two in the floor, two exhaust fans in
/// the roof and one in the back, a motherboard with memory modules, a processor under a tower cooler of fins with its own fan, a graphics
/// card with its fans and fins, the power supply's cover with the Mazesta logo on it. Front is at low x, height is y, the glass is at high z.
/// Cells are about 3 mm. It is a simplified model to load a processor with and to show how such air moves, not a thermal design of any
/// real case: nothing heats the air.
/// </summary>
public static class PcCase
{
    public const int Nx = 208, Ny = 192, Nz = 112;
    /// <summary>The case's outside, [Low, High) in cells; its walls are two cells thick.</summary>
    public static readonly Vector3 Low = new(24, 20, 20), High = new(176, 172, 92);
    private const int Wall = 2;
    /// <summary>The air's speed through a fan, in cells a step; the spin it also gets, as a share of that.</summary>
    public const float FanSpeed = 0.1f, Swirl = 0.25f;
    private const float Hub = 6, Depth = 3;
    private static readonly float Mid = (Low.Z + High.Z) / 2;

    private static CaseFan Front(float y) => new(new(Low.X + 1, y, Mid), 0, +1, 20, true, true);
    private static CaseFan Floor(float x) => new(new(x, Low.Y + 1, Mid), 1, +1, 20, true, true);
    private static CaseFan Roof(float x) => new(new(x, High.Y - 1, Mid), 1, +1, 20, true, false);

    public static readonly IReadOnlyList<CaseFan> Fans =
    [
        Front(50), Front(96), Front(142), Floor(46), Floor(90), Roof(88), Roof(134),
        new(new(High.X - 1, 136, Mid), 0, +1, 20, true, false),
        new(new(97, 134, 50), 0, +1, 17, false, false),                                              // the processor cooler's
        new(new(104, 81, 44), 1, +1, 13, false, false), new(new(140, 81, 44), 1, +1, 13, false, false),   // the graphics card's, blowing up into its fins
    ];

    public static readonly IReadOnlyList<CasePart> Parts = Build();

    private static List<CasePart> Build()
    {
        List<CasePart> parts =
        [
            new("board", new(60, 62, 24), new(173, 166, 26), 0x14503C),
            new("cooler base", new(102, 124, 26), new(124, 144, 30), 0xB87333),
            new("gpu plate", new(80, 94, 26), new(173, 97, 66), 0x2A2E36),
            new("gpu bracket", new(171, 82, 26), new(173, 97, 66), 0x8A8F98),
            new("supply cover", new(112, 22, 22), new(174, 56, 88), 0x1C1F26),
        ];
        // The cooler's tower: thin fins across the air's way, with gaps it passes through toward the back.
        for (int x = 102; x < 128; x += 4) parts.Add(new("fin", new(x, 114, 30), new(x + 1, 156, 68), 0xC9CED6));
        // The card's fins stand between its fans and its plate; the air leaves between them to the sides.
        for (int x = 86; x < 170; x += 5) parts.Add(new("gpu fin", new(x, 85, 26), new(x + 1, 94, 64), 0x9AA0AA));
        for (int i = 0; i < 4; i++) parts.Add(new("memory", new(68 + 5 * i, 112, 26), new(69 + 5 * i, 156, 38), 0x3B6FD4));
        return parts;
    }

    /// <summary>How far a cell is from a fan's axis, and how far along it from the fan's middle.</summary>
    private static (float Out, float Along, float A, float B) Around(CaseFan f, int x, int y, int z)
    {
        var d = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) - f.Centre;
        float along = f.Axis == 0 ? d.X : f.Axis == 1 ? d.Y : d.Z, a = f.Axis == 0 ? d.Y : f.Axis == 1 ? d.Z : d.X, b = f.Axis == 0 ? d.Z : f.Axis == 1 ? d.X : d.Y;
        return (MathF.Sqrt(a * a + b * b), along, a, b);
    }

    private static bool InShell(int x, int y, int z)
        => x >= Low.X && x < High.X && y >= Low.Y && y < High.Y && z >= Low.Z && z < High.Z
           && (x < Low.X + Wall || x >= High.X - Wall || y < Low.Y + Wall || y >= High.Y - Wall || z < Low.Z + Wall || z >= High.Z - Wall);

    /// <summary>Whether a cell is solid; <paramref name="logo"/> says where the logo is.</summary>
    public static bool Solid(int x, int y, int z, Func<int, int, int, bool>? logo)
    {
        foreach (var f in Fans)
        {
            var (r, along, _, _) = Around(f, x, y, z);
            if (MathF.Abs(along) > Depth / 2 + 0.5f || r >= f.Radius) continue;
            return r < Hub;   // the hub; the rest of a fan's disk is open, through the wall too
        }
        if (InShell(x, y, z)) return true;
        foreach (var p in Parts) if (p.Holds(x, y, z)) return true;
        return logo?.Invoke(x, y, z) ?? false;
    }

    /// <summary>The velocity a cell is held at: a fan's cells blow along its axis, spinning a little; the box's outermost cells are still
    /// air, so what the exhausts blow out does not come round the periodic box. Null elsewhere.</summary>
    public static (float X, float Y, float Z)? Held(int x, int y, int z)
    {
        if (x < 2 || x >= Nx - 2 || y < 2 || y >= Ny - 2 || z < 2 || z >= Nz - 2) return (0, 0, 0);
        foreach (var f in Fans)
        {
            var (r, along, a, b) = Around(f, x, y, z);
            if (MathF.Abs(along) > Depth / 2 || r >= f.Radius || r < Hub) continue;
            float forward = f.Way * FanSpeed, spin = Swirl * FanSpeed / f.Radius, ta = -b * spin, tb = a * spin;
            return f.Axis switch { 0 => (forward, ta, tb), 1 => (tb, forward, ta), _ => (ta, tb, forward) };
        }
        return null;
    }

    public static LbmSetup Setup(Func<int, int, int, bool>? logo)
        => new(Nx, Ny, Nz, 1f / 0.52f, 0, 0, (x, y, z) => Solid(x, y, z, logo), null, Held, 0.12f);
}
