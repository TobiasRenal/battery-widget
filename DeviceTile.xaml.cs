using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BatteryWidget;

public partial class DeviceTile : UserControl
{
    private readonly SolidColorBrush stroke = new();

    internal DeviceTile()
    {
        InitializeComponent();
        Arc.Stroke = stroke;
    }

    internal void Update(Peripheral item, double width, bool single)
    {
        Width = width;
        DeviceName.FontSize = width < 100 ? 11 : 12;
        Height = single ? 82 : 126;
        Layout.Orientation = single ? Orientation.Horizontal : Orientation.Vertical;
        Labels.Width = single ? 172 : width - 6;
        Labels.Margin = single ? new Thickness(20,0,0,0) : new Thickness(0,5,0,0);
        Reading.HorizontalAlignment = DeviceName.HorizontalAlignment =
            single ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        if (Equals(DataContext, item)) return;
        BatteryPalette.Update(stroke, item.Level, false, SystemParameters.ClientAreaAnimation
            && item.Level.HasValue && DataContext is Peripheral { Level: not null });
        DataContext = item;
        ToolTip = item.Level.HasValue ? $"{item.Name} · {item.Value}" : $"{item.Name} · Data baterai tidak tersedia";
        Track.StrokeDashArray = item.Level.HasValue ? null : new DoubleCollection { 1.5, 1.5 };
        double from = (double)GetValue(LevelProperty);
        double target = item.Level ?? 0;
        SetValue(LevelProperty, target);
        BeginAnimation(LevelProperty, SystemParameters.ClientAreaAnimation && item.Level.HasValue
            ? Ease(from, target, 480) : null);
    }

    private static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        "Level", typeof(double), typeof(DeviceTile), new PropertyMetadata(0d, (d, e) =>
            ((DeviceTile)d).Arc.Data = RingGeometry.Create((double)e.NewValue, 29, 5)));

    internal static DoubleAnimation Ease(double from, double to, int ms) =>
        new(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };

    internal FrameworkElement[] MovingParts => new FrameworkElement[] { Gauge, Reading, DeviceName };

    internal Task ExitAsync()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fade = Ease(Opacity, 0, 190);
        fade.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
        fade.Completed += (_, _) => done.TrySetResult();
        Opacity = 0;
        BeginAnimation(OpacityProperty, fade);
        RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(1, .9, 190));
        RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, Ease(1, .9, 190));
        return done.Task;
    }

    internal void Enter()
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        BeginAnimation(OpacityProperty, Ease(0, 1, 260));
        RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(.83, 1, 300));
        RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, Ease(.83, 1, 300));
    }
}


