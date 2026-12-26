using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace BatteryWidget;

internal static class WidgetLog
{
    private static readonly object Gate = new();
    internal static void Error(string source, Exception error)
    {
        lock (Gate)
        {
            try
            {
                var dir = Directory.CreateDirectory(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryWidget"));
                var file = new FileInfo(Path.Combine(dir.FullName, "widget.log"));
                if (file.Exists && file.Length > 128 * 1024) file.MoveTo(file.FullName + ".old", true);
                File.AppendAllText(Path.Combine(dir.FullName, "widget.log"),
                    $"{DateTimeOffset.Now:O} {source}: {error.GetType().Name} {error.TargetSite?.Name} 0x{error.HResult:X8}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}

public partial class MainWindow
{
    private readonly DispatcherTimer timer = new();
    private readonly DispatcherTimer bluetoothTimer = new();
    private bool verifyConnection;
    private readonly DispatcherTimer powerDebounce = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly List<DeviceWatcher> watchers = new();
    private readonly List<IntPtr> registrations = new();
    private HwndSource? source;
    private CancellationTokenSource? scan;
    private bool motionPaused;
    private bool closed, suspended, locked, pending, busy, active;
    private int failures;
    private BluetoothMonitor bluetooth = new();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterPowerSettingNotification(IntPtr hwnd, ref Guid setting, int flags);
    [DllImport("user32.dll")]
    private static extern bool UnregisterPowerSettingNotification(IntPtr handle);
    [DllImport("wtsapi32.dll")]
    private static extern bool WTSRegisterSessionNotification(IntPtr hwnd, int flags);
    [DllImport("wtsapi32.dll")]
    private static extern bool WTSUnRegisterSessionNotification(IntPtr hwnd);

    private void StartMonitoring(object sender, RoutedEventArgs args)
    {
        Loaded -= StartMonitoring;
        source = (HwndSource)PresentationSource.FromVisual(this)!;
        source.AddHook(HandleMessage);
        EnableGlass();
        WTSRegisterSessionNotification(source.Handle, 0);
        foreach (var id in new[] { "5d3e9a59-e9d5-4b00-a6bd-ff34ff516548",
                                  "a7ad8041-b45a-4cae-87a3-eecbb468a9e1" })
        {
            Guid setting = new(id);
            var handle = RegisterPowerSettingNotification(source.Handle, ref setting, 0);
            if (handle != IntPtr.Zero) registrations.Add(handle);
            else WidgetLog.Error("power subscription", new System.ComponentModel.Win32Exception());
        }
        timer.Tick += (_, _) => RefreshBattery();
        powerDebounce.Tick += (_, _) => { powerDebounce.Stop(); RefreshBattery(); };
        bluetoothTimer.Tick += async (_, _) => await RefreshDevices();
        StateChanged += (_, _) => UpdateActivity();
        IsVisibleChanged += (_, _) => UpdateActivity();
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(AdjustDisplay);
        UpdateActivity();
    }

    private IntPtr HandleMessage(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (closed) return IntPtr.Zero;
        switch (message)
        {
            case 0x001A: // WM_SETTINGCHANGE
            case 0x031A: // WM_THEMECHANGED
                if (settings.FollowWindowsTheme) Dispatcher.InvokeAsync(WindowsThemeChanged);
                break;
            case 0x21: // WM_MOUSEACTIVATE
                handled = true;
                return new IntPtr(3); // MA_NOACTIVATE
            case 0x1E: Dispatcher.InvokeAsync(CheckAlerts); break;
            case 0x312: // WM_HOTKEY
                if ((int)w == ShowKey) ToggleWidget();
                handled = true;
                break;
            case 0x218: // WM_POWERBROADCAST
                switch ((int)w)
                {
                    case 4: alertTimer.Stop(); suspended = true; UpdateActivity(); break;
                    case 7: case 18: suspended = false; UpdateActivity(); Dispatcher.InvokeAsync(CheckAlerts); break;
                    case 10: case 0x8013:
                        if (active)
                        {
                            // Coalesce bursts of AC and percentage notifications.
                            powerDebounce.Stop();
                            powerDebounce.Start();
                        }
                        break;
                }
                break;
            case 0x2B1: // WM_WTSSESSION_CHANGE
                if ((int)w is 7 or 8) { locked = (int)w == 7; UpdateActivity(); }
                break;
            case 0x47: // WM_WINDOWPOSCHANGED
                if (active && WindowState != WindowState.Minimized) frost.Position(true);
                break;
            case 0x7E: // Display topology changed
                Dispatcher.InvokeAsync(() =>
                {
                    if (!closed && !dragging) RestorePlacement();
                    AdjustDisplay();
                });
                break;
        }
        return IntPtr.Zero;
    }

    private void UpdateActivity()
    {
        bool pauseMotion = closed || suspended || locked;
        if (pauseMotion != motionPaused)
        {
            motionPaused = pauseMotion;
            clockView?.PauseClock(pauseMotion);
            weatherView?.PauseSky(pauseMotion);
        }
        bool visible = !closed && !suspended && !locked && IsVisible && WindowState != WindowState.Minimized;
        if (active == visible) return;
        active = visible;
        frost.Position(active);
        if (!active)
        {
            timer.Stop();
            powerDebounce.Stop();
            bluetoothTimer.Stop();
            scan?.Cancel();
            StopWatchers();
            Pulse(false);
            return;
        }
        WindowsThemeChanged();
        bluetooth = new BluetoothMonitor();
        estimate = new BatteryEstimate();
        bool restartPulse = wasCharging;
        RefreshBattery();
        if (restartPulse && wasCharging) Pulse(true);
        StartWatchers();
        QueuePlacement();
        ScheduleScan(50);
    }

    private void StopMonitoring()
    {
        closed = true;
        UpdateActivity();
        if (source != null)
        {
            WTSUnRegisterSessionNotification(source.Handle);
            source.RemoveHook(HandleMessage);
        }
        foreach (var handle in registrations) UnregisterPowerSettingNotification(handle);
        registrations.Clear();
    }

    private void StartWatchers()
    {
        if (!active || watchers.Count != 0) return;
        try
        {
            foreach (var filter in new[] {
                BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected),
                BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected) })
            {
                var watcher = DeviceInformation.CreateWatcher(filter, new[] { BluetoothMonitor.IsConnected },
                    DeviceInformationKind.AssociationEndpoint);
                watchers.Add(watcher);
                watcher.Added += OnAdded;
                watcher.Removed += OnRemoved;
                watcher.Updated += OnUpdated;
                watcher.Stopped += OnStopped;
                watcher.Start();
            }
        }
        catch (Exception e) { WidgetLog.Error("Bluetooth watcher", e); StopWatchers(); }
    }

    private void StopWatchers()
    {
        foreach (var watcher in watchers)
        {
            watcher.Added -= OnAdded;
            watcher.Removed -= OnRemoved;
            watcher.Updated -= OnUpdated;
            watcher.Stopped -= OnStopped;
            try
            {
                if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                    watcher.Stop();
            }
            catch (Exception e) { WidgetLog.Error("watcher stop", e); }
        }
        watchers.Clear();
    }

    private void OnAdded(DeviceWatcher sender, DeviceInformation info) => Changed(sender);
    private void OnRemoved(DeviceWatcher sender, DeviceInformationUpdate info) => Changed(sender, true);
    private void OnUpdated(DeviceWatcher sender, DeviceInformationUpdate info)
    {
        if (info.Properties.ContainsKey(BluetoothMonitor.IsConnected)) Changed(sender, true);
        else if (info.Properties.ContainsKey("System.ItemNameDisplay")) Changed(sender);
    }
    private void Changed(DeviceWatcher sender, bool connectionChanged = false) => Dispatcher.InvokeAsync(() =>
    {
        if (!active || !watchers.Contains(sender)) return;
        if (connectionChanged)
        {
            // Windows can report a removal before both Classic and LE queries settle.
            verifyConnection = true;
            if (!refreshing)
            {
                bluetooth = new BluetoothMonitor();
                scan?.Cancel();
            }
        }
        ScheduleScan(180);
    });
    private void OnStopped(DeviceWatcher sender, object args) => Dispatcher.InvokeAsync(() =>
    {
        if (!watchers.Contains(sender)) return;
        StopWatchers();
        ScheduleScan(3000);
    });

    // Watchers handle connects immediately. Keep a slower fallback for missed events.
    private int NormalScanDelay => displayed.Count == 0 ? 180000 : 30000;

    private void ScheduleScan(int milliseconds)
    {
        if (!active) return;
        if (busy || refreshing) { pending = true; return; }
        bluetoothTimer.Stop();
        bluetoothTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        bluetoothTimer.Start();
    }

    private async Task RefreshDevices()
    {
        bluetoothTimer.Stop();
        if (!active || busy || refreshing) return;
        busy = true;
        bool verify = verifyConnection;
        verifyConnection = false;
        StartWatchers();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        scan = timeout;
        var monitor = bluetooth;
        try
        {
            var rows = await Task.Run(() => monitor.ReadAsync(timeout.Token), timeout.Token)
                .WaitAsync(timeout.Token);
            if (!active || timeout.IsCancellationRequested || monitor != bluetooth) return;
            failures = 0;
            await DisplayDevices(rows);
        }
        catch (Exception error)
        {
            if (!active || monitor != bluetooth) return;
            WidgetLog.Error("Bluetooth refresh", error);
            bluetooth = new BluetoothMonitor();
            if (++failures == 2)
                await DisplayDevices(new[] { new Peripheral("Bluetooth tidak tersedia", "\uE702", null) });
        }
        finally
        {
            busy = false;
            scan = null;
            int delay = pending ? 180 : verify ? 1500 : failures > 0 || watchers.Count == 0 ? 8000 :
                NormalScanDelay;
            pending = false;
            ScheduleScan(delay);
        }
    }

    private void Pulse(bool on)
    {
        var pulse = on && active && SystemParameters.ClientAreaAnimation
            ? new DoubleAnimation(1, .65, TimeSpan.FromSeconds(1.1))
            {
                AutoReverse = true, RepeatBehavior = new RepeatBehavior(2),
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            } : null;
        laptop.Pulse(pulse);
    }
}
