using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace BatteryWidget;

public partial class MainWindow
{
    private WeatherWindow? weatherView;
    private readonly DispatcherTimer weatherFit = new() { Interval = TimeSpan.FromMilliseconds(350) };

    private void SetWeather(bool show)
    {
        if (!show) { weatherView?.Close(); return; }
        if (weatherView != null) return;
        var view = weatherView = new WeatherWindow(this);
        view.SetLayout(settings.WeatherLayout);
        var area = SystemParameters.WorkArea;
        view.Left = settings.WeatherX ?? area.Left + 12;
        view.Top = settings.WeatherY ?? area.Top + 12;
        view.Closed += (_, _) =>
        {
            weatherFit.Stop();
            weatherFit.Tick -= FitForecast;
            weatherView = null;
            if (desktopStopped) return;
            settings = settings with { WeatherVisible = false };
            SavePreferences();
        };
        weatherFit.Tick += FitForecast;
        settings = settings with { WeatherVisible = true };
        view.Show();
        QueuePlacement();
        SavePreferences();
    }

    private void ChooseWeather(object sender, RoutedEventArgs e) =>
        SetForecastLayout((WeatherLayout)int.Parse((string)((FrameworkElement)sender).Tag));

    private void SetForecastLayout(WeatherLayout layout)
    {
        settings = settings with { WeatherLayout = layout };
        if (weatherView == null) SetWeather(true);
        else weatherView.SetLayout(layout);
        SavePreferences();
    }

    private void RefreshForecast(object sender, RoutedEventArgs e) => weatherView?.Refresh();
    private void ToggleWeatherLock(object sender, RoutedEventArgs e)
    {
        settings = settings with { WeatherLocked = WeatherLock.IsChecked };
        SavePreferences();
    }

    private void SaveWeatherPosition()
    {
        if (weatherView is not { IsVisible: true } view || desktopStopped) return;
        settings = settings with { WeatherX = view.Left, WeatherY = view.Top };
        SavePreferences();
    }

    private void QueueWeatherFit()
    {
        if (weatherView == null || desktopStopped) return;
        weatherFit.Stop();
        weatherFit.Start();
    }

    private void FitForecast(object? sender, EventArgs e)
    {
        if (weatherView is not { IsVisible: true } view) { weatherFit.Stop(); return; }
        if (dragging || resizing || view.Motion.Busy || calendar?.Motion.Busy == true || batterySlide?.Running == true) return;
        weatherFit.Stop();
        var handle = new WindowInteropHelper(view).Handle;
        if (!GetWindowRect(handle, out var rect) || !WorkArea(MonitorFromWindow(handle, 2), out var work)) return;
        if (settings.WeatherLocked)
        {
            foreach (Window? peer in new Window?[] { active && !hiding && !LockItem.IsChecked ? this : null,
                settings.CalendarLocked ? null : calendar })
            {
                if (peer is not { IsVisible: true }) continue;
                var hwnd = new WindowInteropHelper(peer).Handle;
                if (MonitorFromWindow(hwnd,2) != MonitorFromWindow(handle,2) || !GetWindowRect(hwnd,out var r)
                    || !TooClose(r,rect,(int)Math.Round(12 * Scale))) continue;
                var slot = DesktopSlot(peer,r,work,new Pixel(r.Left,r.Top),false);
                if (slot.X == r.Left && slot.Y == r.Top) continue;
                SlideWidget(peer == calendar,slot,r,work);
                QueueWeatherFit();
                return;
            }
            if (settings.WeatherX != view.Left || settings.WeatherY != view.Top) SaveWeatherPosition();
            return;
        }
        var target = DesktopSlot(view,rect, work, new Pixel(rect.Left, rect.Top), false);
        if (target.X != rect.Left || target.Y != rect.Top) view.Motion.Slide(target, rect, work);
        else if (settings.WeatherX != view.Left || settings.WeatherY != view.Top) SaveWeatherPosition();
    }

    // Search the grid and all adjacent edges together so a second neighbor cannot undo a snap.
    private Pixel DesktopSlot(Window moving, Bounds rect, Bounds work, Pixel requested, bool drop)
    {
        if (weatherView == null) return requested;
        double scale = System.Windows.Media.VisualTreeHelper.GetDpi(moving).DpiScaleX;
        int gap = (int)Math.Round(12 * scale);
        var peers = new List<Bounds>();
        foreach (Window? peer in new Window?[] { active && !hiding ? this : null, calendar, weatherView })
            if (peer != moving && peer is { IsVisible: true } && GetWindowRect(new WindowInteropHelper(peer).Handle, out var r)
                && r.Left < work.Right && r.Right > work.Left && r.Top < work.Bottom && r.Bottom > work.Top)
                peers.Add(r);
        bool Free(Pixel p) => peers.All(r => !TooClose(At(rect, p), r, gap));
        double Distance(Pixel p) => Math.Pow(p.X - rect.Left, 2) + Math.Pow(p.Y - rect.Top, 2);
        var docks = new List<Pixel>();
        var xs = new List<int> { requested.X, work.Left + gap, work.Right - rect.Width - gap };
        var ys = new List<int> { requested.Y, work.Top + gap, work.Bottom - rect.Height - gap };
        foreach (var r in peers)
        {
            xs.AddRange([r.Left, r.Right - rect.Width, r.Right + gap, r.Left - rect.Width - gap]);
            ys.AddRange([r.Top, r.Bottom - rect.Height, r.Bottom + gap, r.Top - rect.Height - gap]);
            if (drop && Dock(rect, r, work, requested, gap, (int)(48 * scale),
                Math.Min(rect.Right, r.Right) - Math.Max(rect.Left, r.Left),
                Math.Min(rect.Bottom, r.Bottom) - Math.Max(rect.Top, r.Top)) is Pixel p && Free(p)) docks.Add(p);
        }
        if (docks.Count > 0) return docks.MinBy(Distance);
        if (Free(requested)) return requested;
        return (from x in xs from y in ys
                where x >= work.Left + gap && x + rect.Width <= work.Right - gap
                   && y >= work.Top + gap && y + rect.Height <= work.Bottom - gap
                select new Pixel(x,y)).Where(Free).OrderBy(Distance).FirstOrDefault(requested);
    }
}