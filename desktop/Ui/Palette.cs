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
    public static readonly SolidColorBrush Canvas = Make(234, 241, 238);
    public static readonly SolidColorBrush Ink = Make(16, 38, 31);
    public static readonly SolidColorBrush InkSoft = Make(59, 81, 73);
    public static readonly SolidColorBrush Used = Make(44, 110, 149);
    public static readonly SolidColorBrush Reclaimable = Make(242, 169, 0);
    public static readonly SolidColorBrush Free = Make(200, 216, 210);
    public static readonly SolidColorBrush Action = Make(11, 107, 87);
    public static readonly SolidColorBrush ActionHover = Make(8, 82, 68);
    public static readonly SolidColorBrush Danger = Make(198, 32, 25);
    public static readonly SolidColorBrush DangerHover = Make(156, 24, 18);
    public static readonly SolidColorBrush Line = Make(201, 214, 209);
    public static readonly SolidColorBrush Selected = Make(191, 224, 214);

    // Warning banners (same names and values as Ui/Styles.xaml)
    public static readonly SolidColorBrush Amber50 = Make(255, 251, 235);
    public static readonly SolidColorBrush Amber200 = Make(253, 230, 138);
    public static readonly SolidColorBrush Amber800 = Make(146, 64, 14);
}
