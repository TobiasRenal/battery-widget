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
        Arc.Stroke = FillBar.Background = stroke;
    }


    internal void SetLayout(int size, double width, double height, bool last)
    {
        Width = width;
        Height = height;
        Row.Visibility = size == 120 ? Visibility.Visible : Visibility.Collapsed;
        Rings.Visibility = size == 120 ? Visibility.Collapsed : Visibility.Visible;
        Reading.Visibility = size == 100 ? Visibility.Visible : Visibility.Collapsed;
        Separator.Visibility = last ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void Pulse(DoubleAnimation? pulse)
    {
        Arc.BeginAnimation(OpacityProperty, pulse);
        Bolt.BeginAnimation(OpacityProperty, pulse);
        RowBolt.BeginAnimation(OpacityProperty, pulse);
    }

    private bool charging;
    internal void Update(Peripheral item, bool onPower = false)
    {
        if (Equals(DataContext, item) && charging == onPower) return;
        charging = onPower;
        Bolt.Visibility = RowBolt.Visibility = charging ? Visibility.Visible : Visibility.Collapsed;
        BatteryPalette.Update(stroke, item.Level, charging, SystemParameters.ClientAreaAnimation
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
            {
            var tile = (DeviceTile)d;
            double level = (double)e.NewValue;
            tile.Arc.Data = RingGeometry.Create(level, 29, 5);
            tile.FillBar.Width = 19 * level / 100;
        }));

    internal static DoubleAnimation Ease(double from, double to, int ms) =>
        new(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };

    internal FrameworkElement[] MovingParts => new FrameworkElement[] { Layout };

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


