using System;
using System.Windows;
using System.Windows.Media;

namespace BatteryWidget;

internal static class RingGeometry
{
    internal static Geometry? Create(double percent, double center, double thickness)
    {
        if (percent <= 0) return null;
        double radius = center - thickness / 2;
        if (percent >= 99.9999)
        {
            return new EllipseGeometry(new Point(center, center), radius, radius);
        }

        double angle = Math.Tau * percent / 100;
        var end = new Point(center + radius * Math.Sin(angle), center - radius * Math.Cos(angle));
        var arc = new StreamGeometry();
        using (var context = arc.Open())
        {
            context.BeginFigure(new Point(center, center - radius), false, false);
            context.ArcTo(end, new Size(radius, radius), 0, percent > 50,
                SweepDirection.Clockwise, true, false);
        }
        return arc;
    }
}
