namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// The colour of a glowing body at a temperature, worked out from physics rather than picked: Planck's law over the visible spectrum,
/// weighted by the CIE 1931 colour-matching functions (the multi-lobe fit of Wyman, Sloan and Shirley, 2013), turned into linear sRGB and
/// scaled so its brightest channel is 1. How bright the fire is drawn is set apart.
/// </summary>
internal static class Blackbody
{
    /// <summary>CIE 1931 chromaticity of a blackbody at <paramref name="kelvin"/>.</summary>
    public static (double X, double Y, double Z) Xyz(double kelvin)
    {
        double x = 0, y = 0, z = 0;
        static double G(double l, double mu, double below, double above) { double t = (l - mu) / (l < mu ? below : above); return Math.Exp(-0.5 * t * t); }
        for (double l = 380; l <= 780; l += 5)
        {
            double power = 1 / (Math.Pow(l / 560, 5) * (Math.Exp(1.438777e7 / (l * kelvin)) - 1));
            x += power * (1.056 * G(l, 599.8, 37.9, 31.0) + 0.362 * G(l, 442.0, 16.0, 26.7) - 0.065 * G(l, 501.1, 20.4, 26.2));
            y += power * (0.821 * G(l, 568.8, 46.9, 40.5) + 0.286 * G(l, 530.9, 16.3, 31.1));
            z += power * (1.217 * G(l, 437.0, 11.8, 36.0) + 0.681 * G(l, 459.0, 26.0, 13.8));
        }
        double sum = x + y + z; return (x / sum, y / sum, z / sum);
    }

    /// <summary>Linear sRGB, the brightest channel 1; a colour outside the screen's gamut loses its negative channel.</summary>
    public static (float R, float G, float B) Linear(double kelvin)
    {
        var c = Xyz(kelvin);
        double r = Math.Max(0, 3.2406 * c.X - 1.5372 * c.Y - 0.4986 * c.Z), g = Math.Max(0, -0.9689 * c.X + 1.8758 * c.Y + 0.0415 * c.Z), b = Math.Max(0, 0.0557 * c.X - 0.2040 * c.Y + 1.0570 * c.Z);
        double top = Math.Max(r, Math.Max(g, b));
        return ((float)(r / top), (float)(g / top), (float)(b / top));
    }
}
