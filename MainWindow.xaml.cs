using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BatteryWidget;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => MakePassive(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        ApplyAppearance();
        Loaded += StartMonitoring;
        Loaded += StartInteraction;
        Loaded += (_, _) => StartDesktop();
        Loaded += RestoreSettings;

        Panel.SizeChanged += (_, _) => UpdateGlass();
        Closing += (_, _) => { SavePlacement(); StopDesktop(); StopInteraction(); StopMonitoring(); frost.Dispose(); };
    }

    private void ExitWidget(object sender, RoutedEventArgs e) => Close();

    private IReadOnlyList<Peripheral> displayed = Array.Empty<Peripheral>();
    private readonly Dictionary<string, DeviceTile> tiles = new();

    // An exit animation yields to the dispatcher. Never mutate the tile map concurrently.
    private readonly System.Threading.SemaphoreSlim layoutLock = new(1, 1);

    private async Task DisplayDevices(IReadOnlyList<Peripheral> rows)
    {
        await layoutLock.WaitAsync();
        try
        {
            if (!closed) await ArrangeDevices(rows);
        }
        finally { layoutLock.Release(); }
    }

    private async Task ArrangeDevices(IReadOnlyList<Peripheral> rows)
    {
        if (displayed.SequenceEqual(rows)) return;
        if (displayed.Count == rows.Count && displayed.Select(r => r.Key).SequenceEqual(rows.Select(r => r.Key)))
        {
            foreach (var row in rows)
            {
                var tile = tiles[row.Key];
                tile.Update(row, tile.Width, rows.Count == 1);
            }
            displayed = rows;
            return;
        }
        var removed = tiles.Keys.Except(rows.Select(r => r.Key)).ToArray();
        bool animate = SystemParameters.ClientAreaAnimation && active;
        if (removed.Length > 0 && animate)
        {
            await Task.WhenAll(removed.Select(key => tiles[key].ExitAsync()));
            if (closed) return;
        }
        var positions = new Dictionary<FrameworkElement, Point>();
        if (animate)
        {
            foreach (var part in tiles.Values.SelectMany(tile => tile.MovingParts))
                positions[part] = part.TranslatePoint(new Point(), Panel);
        }
        foreach (var key in removed)
        {
            Devices.Children.Remove(tiles[key]);
            tiles.Remove(key);
        }

        int count = rows.Count;
        int columns = count <= 2 ? Math.Max(1, count) : count == 4 ? 2 : 3;
        int lines = (count + columns - 1) / columns;
        double width = (290 - (lines > 2 ? SystemParameters.VerticalScrollBarWidth : 0)) / columns;
        double oldLaptopHeight = LaptopArea.Height;
        LaptopArea.Height = count == 0 ? 198 : 160;
        DeviceArea.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
        double viewport = Math.Min(2, lines) * (count == 1 ? 82 : 126);
        double oldViewport = DeviceScroll.Height;
        DeviceScroll.Height = viewport;
        if (animate && count > 0 && oldViewport > viewport)
            DeviceScroll.BeginAnimation(HeightProperty, Motion(oldViewport, viewport));

        // SizeToContent keeps the transparent window matched to the animated panel.
        double targetHeight = LaptopArea.Height + 2 + (count == 0 ? 0 : viewport + 13);
        double fromHeight = Panel.Height;
        Panel.Height = targetHeight;
        for (int i = 0; i < count; i++)
        {
            var row = rows[i];
            bool added = !tiles.TryGetValue(row.Key, out var tile);
            if (tile == null) tiles[row.Key] = tile = new DeviceTile();
            tile.Update(row, width, count == 1);
            if (Devices.Children.IndexOf(tile) != i)
            {
                if (!added) Devices.Children.Remove(tile);
                Devices.Children.Insert(i, tile);
            }
            if (added) tile.Enter();
        }
        displayed = rows;
        if (!animate) return;
        if (fromHeight != targetHeight)
            Panel.BeginAnimation(HeightProperty, Motion(fromHeight, targetHeight));

        // Measure the new arrangement once, then animate offsets back to zero.
        Panel.UpdateLayout();
        foreach (var part in tiles.Values.SelectMany(tile => tile.MovingParts))
        {
            if (!positions.TryGetValue(part, out var old)) continue;
            var delta = old - part.TranslatePoint(new Point(), Panel);
            Slide(part, delta.X, delta.Y);
        }
        Slide(LaptopArea, 0, (oldLaptopHeight - LaptopArea.Height) / 2);
    }

    private readonly Frost frost = new();

    private void EnableGlass()
    {
        try
        {
            if (source != null && frost.Attach(source.Handle))
            {
                glassReady = true;
                ApplyTint();
                UpdateGlass();
                frost.Position(active);
            }
        }
        catch (Exception e) { DisableGlass(e); }
    }

    private void DisableGlass(Exception error)
    {
        WidgetLog.Error("backdrop", error);
        glassReady = false;
        ApplyTint();
        frost.Dispose();
    }

    private void UpdateGlass()
    {
        try
        {
            frost.Resize(Panel.ActualWidth, Panel.ActualHeight, Panel.CornerRadius.TopLeft,
                VisualTreeHelper.GetDpi(this).DpiScaleX * WidgetScale);
        }
        catch (Exception e) { DisableGlass(e); }
    }

    private void AdjustDisplay()
    {
        if (closed || !IsVisible || WindowState != WindowState.Normal) return;
        FitWindow();
        PositionPassControl();
        InvalidateMeasure();
        UpdateGlass();

    }

    private static DoubleAnimation Motion(double from, double to) =>
        new(from, to, TimeSpan.FromMilliseconds(460))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop
        };

    private static void Slide(FrameworkElement element, double x, double y)
    {
        if (Math.Abs(x) + Math.Abs(y) < .01) return;
        var offset = new TranslateTransform();
        element.RenderTransform = offset;
        offset.BeginAnimation(TranslateTransform.XProperty, Motion(x, 0));
        offset.BeginAnimation(TranslateTransform.YProperty, Motion(y, 0));
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    [StructLayout(LayoutKind.Explicit, Size = 12)]
    private struct PowerStatus
    {
        [FieldOffset(0)] public byte AC;
        [FieldOffset(4)] public int Seconds;
        [FieldOffset(1)] public byte Flags;
        [FieldOffset(2)] public byte Percent;
    }

    private BatteryEstimate estimate = new();

    private void RefreshBattery()
    {
        bool available = GetSystemPowerStatus(out var power)
            && power.Percent <= 100 && (power.Flags & 128) == 0;
        const byte chargingFlag = 8;
        int? percent = available ? power.Percent : null;
        bool charging = available && power.Percent < 100 && (power.Flags & chargingFlag) != 0;
        var flow = available && power.Percent < 100 && (charging || power.AC == 0 && power.Seconds <= 0)
            ? BatteryEstimate.ReadFlow() : default;
        var detail = estimate.Describe(percent, charging, power.AC, power.Seconds, flow, Environment.TickCount64);
        if (Detail.Text != detail) Detail.Text = detail;
        timer.Interval = TimeSpan.FromSeconds(!available ? 8 : charging ? 15 : power.AC == 1 ? 45 : 25);
        if (active) timer.Start();
        ShowBattery(percent, charging);
    }

    private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        "Progress", typeof(double), typeof(MainWindow),
        new PropertyMetadata(0d, (window, e) => ((MainWindow)window).DrawRing((double)e.NewValue)));

    private int? previous;
    private readonly SolidColorBrush stroke = new();

    private bool wasCharging;

    private void ShowBattery(int? percent, bool charging)
    {
        if (previous == percent && wasCharging == charging && Percentage.Text.Length > 0) return;
        bool animate = SystemParameters.ClientAreaAnimation && percent.HasValue;
        if (wasCharging != charging)
        {
            wasCharging = charging;
            Bolt.Visibility = charging ? Visibility.Visible : Visibility.Collapsed;
        }
        Pulse(charging);
        var green = Color.FromRgb(48, 209, 88);
        var color = charging ? green : percent switch
        {
            < 20 => Color.FromRgb(255, 69, 58),
            <= 40 => Color.FromRgb(255, 214, 10),
            _ => green
        };
        Percentage.Text = percent.HasValue ? $"{percent}%" : "—";
        Ring.Stroke = stroke;
        var fromColor = stroke.Color;
        stroke.Color = color;
        if (animate && previous.HasValue && fromColor != color)
            stroke.BeginAnimation(SolidColorBrush.ColorProperty,
                new ColorAnimation(fromColor, color, TimeSpan.FromMilliseconds(280))
                { FillBehavior = FillBehavior.Stop });
        else
            stroke.BeginAnimation(SolidColorBrush.ColorProperty, null);

        double from = (double)GetValue(ProgressProperty);
        double target = percent ?? 0;
        SetValue(ProgressProperty, target);
        if (animate && from != target)
        {
            var duration = TimeSpan.FromMilliseconds(previous.HasValue ? 420 : 750);
            BeginAnimation(ProgressProperty, new DoubleAnimation(from, target, duration)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });
        }
        else
            BeginAnimation(ProgressProperty, null);
        previous = percent;
    }

    private void DrawRing(double percent) =>
        Ring.Data = RingGeometry.Create(percent, 58, Ring.StrokeThickness);
}








