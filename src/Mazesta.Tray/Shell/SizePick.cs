using System.Globalization; using Mazesta.Core.Windows;
namespace Mazesta.Tray.Shell;

/// <summary>The list of longest sides, with a box of its own for any other: shared by "Shrink pictures" and the converter.</summary>
internal sealed class SizePick
{
    public ComboBox List { get; } = new() { Width = 150, Margin = new Padding(4, 4, 12, 0), AccessibleName = TrayText.ResizeSize };
    public Control Other { get; } private readonly TextBox _other = new() { PlaceholderText = "1600", AccessibleName = TrayText.ResizeCustom };

    /// <param name="original">also offers the picture's own size, first</param>
    public SizePick(bool original)
    {
        Theme.Combo(List); if (original) List.Items.Add(TrayText.ConvertOriginal); foreach (int n in ImageFit.Presets) List.Items.Add($"{n} px"); List.Items.Add(TrayText.ResizeCustom);
        Other = Theme.Boxed(_other, 90, 32); Other.Visible = false; Other.Margin = new Padding(0, 4, 12, 0);
        List.SelectedIndexChanged += (_, _) => Other.Visible = List.SelectedIndex == List.Items.Count - 1; List.SelectedIndex = original ? 0 : 1;
    }

    /// <summary>The longest side in pixels; 0 is the picture's own size, null a number that cannot be used.</summary>
    public int? Longest => List.Text == TrayText.ConvertOriginal ? 0 : int.TryParse(Other.Visible ? _other.Text.Trim() : List.Text.Replace(" px", ""), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n is >= 16 and <= 20000 ? n : null;
}
