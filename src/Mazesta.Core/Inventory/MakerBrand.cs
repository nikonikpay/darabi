using System.Text.RegularExpressions;
namespace Mazesta.Core.Inventory;

/// <summary>The name a maker puts on its laptops, from the company name its BIOS gives ("ASUSTeK COMPUTER INC." is ASUS), for the picture of the machine.</summary>
public static partial class MakerBrand
{
    private static readonly (string Start, string Brand)[] Known =
    [
        ("ASUSTeK", "ASUS"), ("ASUS", "ASUS"), ("LENOVO", "Lenovo"), ("Hewlett", "HP"), ("HP", "HP"), ("Dell", "DELL"), ("Alienware", "ALIENWARE"), ("Acer", "acer"), ("Gateway", "Gateway"), ("Packard Bell", "Packard Bell"),
        ("Micro-Star", "MSI"), ("MSI", "MSI"), ("GIGABYTE", "GIGABYTE"), ("Giga-Byte", "GIGABYTE"), ("AORUS", "AORUS"), ("Razer", "RAZER"), ("Microsoft", "Microsoft"), ("Apple", "Apple"),
        ("SAMSUNG", "SAMSUNG"), ("LG", "LG"), ("HUAWEI", "HUAWEI"), ("HONOR", "HONOR"), ("TIMI", "Xiaomi"), ("Xiaomi", "Xiaomi"), ("TOSHIBA", "TOSHIBA"), ("Dynabook", "dynabook"), ("FUJITSU", "FUJITSU"),
        ("Sony", "SONY"), ("VAIO", "VAIO"), ("Panasonic", "Panasonic"), ("MEDION", "MEDION"), ("Framework", "framework"), ("CLEVO", "CLEVO"), ("Notebook", ""),   // "Notebook" is what a bare Clevo chassis says: no maker
    ];

    /// <summary>Null when the BIOS names no maker: nothing is written then.</summary>
    public static string? Of(string? manufacturer)
    {
        string name = manufacturer?.Trim() ?? "";
        if (Placeholder.Is(name) || name.Equals("System manufacturer", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (var (start, brand) in Known) if (Regex.IsMatch(name, $"^{Regex.Escape(start)}(?![a-z])", RegexOptions.IgnoreCase)) return brand.Length == 0 ? null : brand;
        name = Company().Replace(name, "").Trim(' ', ',', '.');
        return name.Length is > 0 and <= 24 ? name : null;
    }

    [GeneratedRegex(@"[\s,]+(inc|corp|corporation|co|ltd|llc|gmbh|ag|sa|company|limited|computers?|electronics|technology|international|group)\b\.?", RegexOptions.IgnoreCase)]
    private static partial Regex Company();
}
