using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace DonDia;

/// <summary>Right-aligned polyline points for a 0..100 history in a w x h box.</summary>
internal static class Sparkline
{
    public const int MaxPoints = 30;

    public static PointCollection Build(IReadOnlyList<double> history, double width, double height)
    {
        double w = width > 10 ? width : 220;
        double h = height > 10 ? height : 34;
        var pts = new PointCollection();
        int count = history.Count;
        if (count == 0) return pts;
        if (count == 1)
        {
            double y = Y(history[0], h);
            pts.Add(new Point(0, y));
            pts.Add(new Point(w, y));
            return pts;
        }
        double step = w / (MaxPoints - 1);
        double startX = w - (count - 1) * step;
        for (int i = 0; i < count; i++)
            pts.Add(new Point(startX + i * step, Y(history[i], h)));
        return pts;
    }

    private static double Y(double value, double h) => h - (value / 100d) * (h - 4) - 2;
}
