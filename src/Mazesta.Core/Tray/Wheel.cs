namespace Mazesta.Core.Tray;

/// <summary>The round menu's geometry and what letting go of its shortcut means; the drawing is the tray's.</summary>
public static class Wheel
{
    /// <summary>A shortcut let go sooner than this, with the pointer still in the middle, was a tap: the menu stays for a click.</summary>
    public const int TapMs = 300;

    /// <summary>The option under a point given from the wheel's middle (y grows downwards): the first is at the top and the rest follow clockwise. Null in the middle.
    /// There is no outer limit, so a long quick move toward an option chooses it too.</summary>
    public static int? At(double x, double y, double inner, int count)
    {
        if (count < 1 || x * x + y * y < inner * inner) return null;
        double turn = Math.Atan2(x, -y) / (2 * Math.PI); return (int)Math.Floor((turn + 1) * count + 0.5) % count;
    }

    /// <summary>What letting go of the shortcut does: run the option pointed at, close, or stay open after a tap.</summary>
    public static WheelEnd LetGo(int? chosen, double heldMs) => chosen is not null ? WheelEnd.Run : heldMs < TapMs ? WheelEnd.Stay : WheelEnd.Close;
}

public enum WheelEnd { Run, Close, Stay }
