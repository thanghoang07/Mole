using System.Windows.Media;

namespace DonDia;

/// <summary>
/// Shared, frozen brushes for colours the code sets at run time. Frozen brushes are
/// immutable, allocation-free per update and safe to build off the UI thread (tests).
/// </summary>
internal static class Palette
{
    private static SolidColorBrush Make(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    // Semantic palette (same names and values as Ui/Styles.xaml)
    public static readonly SolidColorBrush Canvas = Make(243, 246, 245);
    public static readonly SolidColorBrush Ink = Make(24, 48, 43);
    public static readonly SolidColorBrush InkSoft = Make(82, 102, 95);
    public static readonly SolidColorBrush Used = Make(91, 122, 140);
    public static readonly SolidColorBrush Reclaimable = Make(217, 162, 27);
    public static readonly SolidColorBrush Free = Make(220, 229, 226);
    public static readonly SolidColorBrush Action = Make(29, 91, 79);
    public static readonly SolidColorBrush ActionHover = Make(23, 74, 64);
    public static readonly SolidColorBrush Danger = Make(179, 38, 30);
    public static readonly SolidColorBrush DangerHover = Make(143, 30, 24);
    public static readonly SolidColorBrush Line = Make(211, 221, 218);

    // Warning banners (same names and values as Ui/Styles.xaml)
    public static readonly SolidColorBrush Amber50 = Make(255, 251, 235);
    public static readonly SolidColorBrush Amber200 = Make(253, 230, 138);
    public static readonly SolidColorBrush Amber800 = Make(146, 64, 14);
}
