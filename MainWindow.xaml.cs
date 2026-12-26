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
        AttachEditor(this);
        SourceInitialized += (_, _) => MakePassive(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        cardFit.Tick += FitCards;
        Devices.Children.Add(laptop);
        WidgetFeedback.Attach(this, Devices);
        ApplyAppearance();
        Loaded += StartMonitoring;
        Loaded += StartInteraction;
        Loaded += (_, _) => StartDesktop();
        Loaded += RestoreSettings;
        alertTimer.Tick += (_,_) => CheckAlerts();
        Loaded += (_,_) => Dispatcher.InvokeAsync(CheckAlerts);

        Panel.SizeChanged += (_, _) => UpdateGlass();
        Closing += (_, _) => { SavePlacement(); StopDesktop(); StopInteraction(); StopMonitoring(); frost.Dispose(); };
    }

    private void ExitWidget(object sender, RoutedEventArgs e) => Dispatcher.InvokeAsync(Close);

    private IReadOnlyList<Peripheral> displayed = Array.Empty<Peripheral>();
    private readonly Dictionary<string, DeviceTile> tiles = new();

    // An exit animation yields to the dispatcher. Never mutate the tile map concurrently.
    private readonly System.Threading.SemaphoreSlim layoutLock = new(1, 1);

    private async Task DisplayDevices(IReadOnlyList<Peripheral> rows)
    {
        await layoutLock.WaitAsync();
        try
        {
            if (!closed)
            {
                await ArrangeDevices(rows);
                UpdateTrayTip();
            }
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
                tile.Update(row);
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
        DeviceScroll.ScrollToLeftEnd();
        DeviceScroll.ScrollToTop();
        for (int i = 0; i < count; i++)
        {
            var row = rows[i];
            bool added = !tiles.TryGetValue(row.Key, out var tile);
            if (tile == null) tiles[row.Key] = tile = new DeviceTile();
            tile.Update(row);
            if (Devices.Children.IndexOf(tile) != i + 1)
            {
                if (!added) Devices.Children.Remove(tile);
                Devices.Children.Insert(i + 1, tile);
            }
            if (added) tile.Enter();
        }
        displayed = rows;
        LayoutBattery();
        if (!animate) return;

        // Measure the new arrangement once, then animate offsets back to zero.
        Panel.UpdateLayout();
        foreach (var part in tiles.Values.SelectMany(tile => tile.MovingParts))
        {
            if (!positions.TryGetValue(part, out var old)) continue;
            var delta = old - part.TranslatePoint(new Point(), Panel);
            Slide(part, delta.X, delta.Y);
        }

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
                VisualTreeHelper.GetDpi(this).DpiScaleX);
        }
        catch (Exception e) { DisableGlass(e); }
    }

    private void AdjustDisplay()
    {
        if (closed || !IsVisible || WindowState != WindowState.Normal) return;
        FitWindow();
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
        batteryDetail = detail;
        // Keep the estimate fresh even when the charge percentage stays constant.
        int seconds = (registrations.Count == 2, available, charging, power.AC) switch
        {
            (true, false, _, _) or (true, _, false, 1) => 60,
            (true, _, true, _) => 30,
            (true, _, _, _) => 45,
            (false, false, _, _) => 8,
            (false, _, true, _) => 15,
            (false, _, _, 1) => 45,
            _ => 25
        };
        timer.Interval = TimeSpan.FromSeconds(seconds);
        if (active && !timer.IsEnabled) timer.Start();
        ShowBattery(percent, charging);
        UpdateTrayTip();
    }


    private readonly DeviceTile laptop = new();
    private string batteryPercent = "", batteryDetail = "";
    private int? previous;
    private bool wasCharging;

    private void ShowBattery(int? percent, bool charging)
    {
        var item = new Peripheral("Laptop", "\uE7F8", percent);
        laptop.Update(item, charging);
        laptop.ToolTip = $"Laptop · {item.Value}\n{batteryDetail}";
        if (previous == percent && wasCharging == charging && batteryPercent.Length > 0) return;
        previous = percent;
        wasCharging = charging;
        batteryPercent = item.Value;
        Pulse(charging);
    }
}
