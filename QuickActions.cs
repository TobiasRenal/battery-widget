using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BatteryWidget;

public partial class MainWindow
{
    private Frost? menuFrost;
    private HwndSource? menuPopup;
    private SettingsWindow? settingsWindow;
    private ToolTip? deviceTip;
    private string lastTip = "";
    private long lastHiddenRefresh = -15000;
    private bool refreshing;
    private int refreshSequence;

    private string FullTip { get; set; } = "";
    private string? tipPercent, tipDetail;
    private System.Collections.Generic.IReadOnlyList<Peripheral>? tipDevices;

    private string NativeTip()
    {
        var text = FullTip;
        if (text.Length <= 127) return text;
        return $"Laptop   {batteryPercent}\n{displayed.Count} perangkat · Buka Pengaturan";
    }

    private void UpdateTrayTip()
    {
        if (desktopStopped) return;
        if (tipPercent != batteryPercent || tipDetail != batteryDetail || tipDevices != displayed)
        {
            tipPercent = batteryPercent;
            tipDetail = batteryDetail;
            tipDevices = displayed;
            var laptop = $"Laptop   {tipPercent}  ·  {tipDetail}";
            FullTip = displayed.Count == 0 ? laptop : string.Join("\n",
                displayed.Select(d => $"{d.Name}   {d.Value}").Prepend(laptop));
            if (deviceTip != null) deviceTip.Content = FullTip;
            settingsWindow?.Sync();
        }
        if (!trayReady || lastTip == FullTip) return;
        var data = TrayData();
        if (Shell_NotifyIconW(1, ref data)) lastTip = FullTip;
        else { trayReady = false; shellRetry.Start(); }
    }

    private void ShowFullTip()
    {
        if (FullTip.Length <= 127 || ContextMenu.IsOpen) return;
        deviceTip ??= new ToolTip { Placement = PlacementMode.Mouse, MaxWidth = 480, Padding = new Thickness(12) };
        deviceTip.Content = FullTip;
        deviceTip.IsOpen = true;
    }

    private void CloseTip()
    {
        if (deviceTip != null) deviceTip.IsOpen = false;
    }

    private void UpdateMenuTheme()
    {
        var resources = ContextMenu.Resources;
        resources["MenuInk"] = lightMode ? Brushes.Black : Brushes.White;
        resources["MenuLine"] = new SolidColorBrush(lightMode ? Color.FromArgb(40,0,0,0) : Color.FromArgb(55,255,255,255));
        resources["SubSurface"] = new SolidColorBrush(lightMode ? Color.FromRgb(246,247,250) : Color.FromRgb(40,42,49));
        resources["MenuSurface"] = menuFrost == null ? resources["SubSurface"] :
            new SolidColorBrush(lightMode ? Color.FromArgb(208,244,246,250) : Color.FromArgb(198,30,32,39));
    }

    private void MenuOpened(object sender, RoutedEventArgs e)
    {
        // A rapid reopen can happen before the previous popup finishes closing.
        ClearMenuGlass();
        if (!ContextMenu.IsOpen || desktopStopped) return;
        BatteryChoice.IsChecked = !hiding && IsVisible;
        BatteryChoice.IsEnabled = HideItem.IsEnabled;
        ClockChoice.IsChecked = CardShown(clockView);
        ClockLock.IsChecked = settings.ClockLocked;
        foreach (MenuItem item in ClockMenu.Items)
            item.IsChecked = (string)item.Tag == ((int)settings.ClockLayout).ToString();
        WeatherChoice.IsChecked = CardShown(weatherView);
        WeatherLock.IsChecked = settings.WeatherLocked;
        foreach (var entry in WeatherMenu.Items)
            if (entry is MenuItem option && option.Tag is string tag)
                option.IsChecked = tag == ((int)settings.WeatherLayout).ToString();
        CalendarChoice.IsChecked = CardShown(calendar);
        CalendarLock.IsChecked = settings.CalendarLocked;
        foreach (MenuItem item in LayoutMenu.Items)
            item.IsChecked = (string)item.Tag == ((int)settings.CalendarLayout).ToString();
        HideItem.Header = hiding || !IsVisible ? "Tampilkan baterai" : "Sembunyikan baterai";
        var menu = ContextMenu;
        WatchMenu();
        menu.UpdateLayout();
        try
        {
            if (menu.IsOpen && menu.IsVisible && PresentationSource.FromVisual(menu) is HwndSource { IsDisposed: false } popup)
            {
                var glass = new Frost();
                menuFrost = glass;
                menuPopup = popup;
                popup.Disposed += MenuPopupDisposed;
                menu.IsVisibleChanged += MenuVisibilityChanged;
                if (glass.Attach(popup.Handle))
                {
                    glass.Resize(menu.ActualWidth, menu.ActualHeight, 13, VisualTreeHelper.GetDpi(menu).DpiScaleX);
                    if (menu.IsOpen && menu.IsVisible && menuFrost == glass) glass.Position(true);
                    else if (menuFrost == glass) ClearMenuGlass();
                }
                else ClearMenuGlass();
            }
        }
        catch (Exception error) { WidgetLog.Error("menu glass", error); ClearMenuGlass(); }
        UpdateMenuTheme();
        if (SystemParameters.ClientAreaAnimation)
            menu.BeginAnimation(OpacityProperty, DeviceTile.Ease(.55, 1, 130));
    }

    private void MenuPopupDisposed(object? sender, EventArgs e)
    {
        if (sender == menuPopup) ClearMenuGlass();
    }

    private void MenuVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false) ClearMenuGlass();
    }

    private void ClearMenuGlass()
    {
        var glass = menuFrost;
        menuFrost = null;
        if (menuPopup != null)
        {
            menuPopup.Disposed -= MenuPopupDisposed;
            menuPopup = null;
            ContextMenu.IsVisibleChanged -= MenuVisibilityChanged;
        }
        glass?.Dispose();
    }

    private void MenuClosed(object sender, RoutedEventArgs e)
    {
        StopWatchingMenu();
        ClearMenuGlass();
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        if (editing) SetEditing(false);
        Dispatcher.InvokeAsync(() =>
        {
            if (closed) return;
            if (settingsWindow == null)
            {
                settingsWindow = new SettingsWindow(this);
                settingsWindow.Activated += (_, _) => ContextMenu.IsOpen = false;
                settingsWindow.Closed += (_, _) => settingsWindow = null;
            }
            settingsWindow.Sync();
            settingsWindow.Show();
            settingsWindow.WindowState = WindowState.Normal;
            settingsWindow.Activate();
        });
    }

    private void ManualRefresh(object sender, RoutedEventArgs e) => RefreshNow(true);

    private void ShowNote(string? message)
    {
        RefreshNote.Text = message ?? "";
        RefreshNote.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
    }

    internal async void RefreshNow(bool manual)
    {
        if (refreshing || closed || suspended || locked) return;
        refreshing = true;
        int sequence = ++refreshSequence;
        ShowNote(manual ? "Memperbarui…" : null);
        RefreshItem.IsEnabled = false;
        RefreshItem.Header = "Memperbarui…";
        settingsWindow?.SetStatus("Memperbarui…", false);
        bool success = false;
        try
        {
            RefreshBattery();
            // Invalidate outstanding cached results. An old scan cannot overwrite this one.
            var fresh = new BluetoothMonitor();
            bluetooth = fresh;
            scan?.Cancel();
            bluetoothTimer.Stop();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            var rows = await Task.Run(() => fresh.ReadAsync(limit.Token), limit.Token).WaitAsync(limit.Token);
            if (closed || locked || suspended || fresh != bluetooth) return;
            await DisplayDevices(rows);
            failures = 0;
            success = true;
        }
        catch (Exception error) { WidgetLog.Error("manual refresh", error); }
        finally
        {
            refreshing = false;
            if (!closed)
            {
                RefreshItem.Header = manual && success ? $"Diperbarui {DateTime.Now:HH:mm:ss}" : "Perbarui baterai";
                RefreshItem.IsEnabled = true;
                settingsWindow?.SetStatus(success ? $"Diperbarui {DateTime.Now:HH:mm:ss}" : "Bluetooth belum diperbarui", true);
                if (active)
                {
                    int delay = pending ? 180 : success ? NormalScanDelay : 8000;
                    pending = false;
                    ScheduleScan(delay);
                }
                if (manual)
                {
                    ShowNote(success ? "Data diperbarui" : "Bluetooth gagal");
                    if (!success && !active && settingsWindow == null && !locked && !suspended)
                        MessageBox.Show("Data Bluetooth belum bisa diperbarui. Coba lagi sebentar.", "Glance");
                    await Task.Delay(1800);
                    if (!closed && sequence == refreshSequence)
                    {
                        ShowNote(null);
                        RefreshItem.Header = "Perbarui baterai";
                    }
                }
            }
        }
    }

    internal void SyncSettings(SettingsWindow window)
    {
        window.SyncTransparency(settings);
        window.SetWidgets(!hiding && IsVisible, CardShown(calendar), HideItem.IsEnabled, settings.CalendarLayout,
            CardShown(weatherView), settings.WeatherLayout, CardShown(clockView), settings.ClockLayout);
        window.SetValues(settings.Size, lightMode, settings.FollowWindowsTheme, LockItem.IsChecked,
            loginEnabled, loginAvailable,
            displayed.Prepend(new Peripheral("Laptop", "\uE7F8", previous)).ToArray(), batteryDetail, wasCharging);
    }

    internal void SetOption(string key, int value)
    {
        switch (key)
        {
            case "battery": SetBattery(value == 1); break;
            case "twelve": settings = settings with { Use12Hour = value == 1 }; ApplyClock(); SavePreferences(); break;
            case "seconds": settings = settings with { ShowSecondsHand = value == 1 }; ApplyClock(); SavePreferences(); break;
            case "clock": SetClock(value == 1); break;
            case "clockLayout": SetClockLayout((ClockLayout)value); break;
            case "weather": SetWeather(value == 1); break;
            case "weatherLayout": SetForecastLayout((WeatherLayout)value); break;
            case "calendarLayout": SetCalendarLayout((CalendarLayout)value); break;
            case "calendar": SetCalendar(value == 1); break;
            case "size": ChangeSize(SizeMenu.Items[value], new()); break;
            case "theme": ChangeTheme(value == 1); break;
            case "followWindows": SetFollowWindows(value == 1); break;
            case "lock": LockItem.IsChecked = value == 1; ToggleLock(this, new()); break;
            case "login": SetLogin(value == 1); break;
            case "reset": ResetSettings(this, new()); break;
        }
        settingsWindow?.Sync();
    }
}
