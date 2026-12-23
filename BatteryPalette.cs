using System;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BatteryWidget;

internal static class BatteryPalette
{
    private static readonly Color Green = Color.FromRgb(48, 209, 88);

    internal static Color Level(int? percent, bool charging) => charging ? Green : percent switch
    {
        null => Colors.Gray,
        < 20 => Color.FromRgb(255, 69, 58),
        <= 40 => Color.FromRgb(255, 214, 10),
        _ => Green
    };

    internal static void Update(SolidColorBrush brush, int? percent, bool charging, bool animate)
    {
        var from = brush.Color;
        var target = Level(percent, charging);
        brush.Color = target;
        brush.BeginAnimation(SolidColorBrush.ColorProperty, animate && from != target
            ? new ColorAnimation(from, target, TimeSpan.FromMilliseconds(280))
              { FillBehavior = FillBehavior.Stop, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }
            : null);
    }
}
