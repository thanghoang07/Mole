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

    public static readonly SolidColorBrush Gray100 = Make(243, 244, 246);
    public static readonly SolidColorBrush Gray300 = Make(209, 213, 219);
    public static readonly SolidColorBrush Gray500 = Make(107, 114, 128);
    public static readonly SolidColorBrush Gray600 = Make(75, 85, 99);
    public static readonly SolidColorBrush Slate500 = Make(100, 116, 139);
    public static readonly SolidColorBrush Slate900 = Make(15, 23, 42);

    public static readonly SolidColorBrush Emerald50 = Make(236, 253, 245);
    public static readonly SolidColorBrush Emerald200 = Make(167, 243, 208);
    public static readonly SolidColorBrush Emerald500 = Make(16, 185, 129);
    public static readonly SolidColorBrush Emerald600 = Make(5, 150, 105);
    public static readonly SolidColorBrush Emerald700 = Make(4, 120, 87);
    public static readonly SolidColorBrush Emerald800 = Make(6, 95, 70);
    public static readonly SolidColorBrush Teal700 = Make(15, 118, 110);

    public static readonly SolidColorBrush Amber50 = Make(255, 251, 235);
    public static readonly SolidColorBrush Amber100 = Make(254, 243, 199);
    public static readonly SolidColorBrush Amber200 = Make(253, 230, 138);
    public static readonly SolidColorBrush Amber500 = Make(245, 158, 11);
    public static readonly SolidColorBrush Amber600 = Make(217, 119, 6);
    public static readonly SolidColorBrush Amber700 = Make(180, 83, 9);
    public static readonly SolidColorBrush Amber800 = Make(146, 64, 14);

    public static readonly SolidColorBrush Red50 = Make(254, 242, 242);
    public static readonly SolidColorBrush Red100 = Make(254, 226, 226);
    public static readonly SolidColorBrush Red200 = Make(254, 202, 202);
    public static readonly SolidColorBrush Red500 = Make(239, 68, 68);
    public static readonly SolidColorBrush Red600 = Make(220, 38, 38);
    public static readonly SolidColorBrush Red700 = Make(185, 28, 28);
    public static readonly SolidColorBrush Red800 = Make(153, 27, 27);

    public static readonly SolidColorBrush Sky100 = Make(224, 242, 254);
    public static readonly SolidColorBrush Sky600 = Make(2, 132, 199);
    public static readonly SolidColorBrush Sky700 = Make(3, 105, 161);
    public static readonly SolidColorBrush Blue50 = Make(239, 246, 255);
    public static readonly SolidColorBrush Blue700 = Make(29, 78, 216);

    /// <summary>Usage bar colour: red from 90 %, amber from 75 %, otherwise <paramref name="normal"/>.</summary>
    public static SolidColorBrush ForUsage(double percent, SolidColorBrush normal) =>
        percent >= 90 ? Red600 : percent >= 75 ? Amber600 : normal;

    /// <summary>Share-of-total bar colour in Analyze: red from 50 %, amber from 25 %.</summary>
    public static SolidColorBrush ForShare(double percent) =>
        percent >= 50 ? Red600 : percent >= 25 ? Amber600 : Teal700;
}
