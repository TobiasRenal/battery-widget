using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BatteryWidget;

public partial class MainWindow
{
    private WidgetSettings settings = WidgetSettings.Read(WidgetSettings.FilePath);
    private bool restoring = true, rightAligned, glassReady, usingFallback;
    private double WidgetScale => settings.Size / 100d;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayInfo
    {
        public int Size;
        public Bounds Screen, Work;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    private delegate bool VisitDisplay(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, VisitDisplay callback, IntPtr data);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool GetDisplay(IntPtr monitor, ref DisplayInfo info);

    private static DisplayInfo FindDisplay(string? device)
    {
        DisplayInfo chosen = default;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = new DisplayInfo { Size = Marshal.SizeOf<DisplayInfo>() };
            if (!GetDisplay(monitor, ref info)) return true;
            bool match = string.Equals(device, info.Device, StringComparison.OrdinalIgnoreCase);
            if (match || (info.Flags & 1) != 0) chosen = info;
            return !match;
        }, IntPtr.Zero);
        return chosen;
    }

    private void RestoreSettings(object sender, RoutedEventArgs args)
    {
        Loaded -= RestoreSettings;
        LockItem.IsChecked = settings.Locked;
        try { LoginItem.IsChecked = LoginStartup.Enabled(); }
        catch (Exception e) { LoginItem.IsEnabled = false; WidgetLog.Error("login status", e); }
        RestorePlacement();
        if (settings.ClickThrough) SetPassThrough(true);
        restoring = false;
        if (settings.Monitor == null) SavePlacement();
    }

    private void RestorePlacement()
    {
        var display = FindDisplay(settings.Monitor);
        if (source == null || display.Work.Width <= 0) return;
        usingFallback = settings.Monitor != null && display.Device != settings.Monitor;
        rightAligned = settings.Right;
        bottomAligned = settings.Bottom;
        var work = display.Work;
        // Enter the intended monitor before measuring the scaled window.
        if (GetWindowRect(source.Handle, out var current) &&
            (current.Left < work.Left || current.Top < work.Top || current.Left >= work.Right || current.Top >= work.Bottom))
            MoveTo(work.Left, work.Top);
        UpdateLayout();
        if (!GetWindowRect(source.Handle, out var r)) return;
        int x = rightAligned ? work.Right - r.Width - (int)Math.Round(12 * Scale)
            : work.Left + (int)Math.Round(settings.X * Scale);
        int y = bottomAligned ? work.Bottom - r.Height - (int)Math.Round(12 * Scale)
            : work.Top + (int)Math.Round(settings.Y * Scale);
        MoveTo(Clamp(x, work.Left, work.Right - r.Width), Clamp(y, work.Top, work.Bottom - r.Height));
        PositionPassControl();
    }

    private void SavePlacement(bool userMove = false)
    {
        if (restoring || source == null || WindowState != WindowState.Normal || (usingFallback && !userMove)) return;
        if (!GetWindowRect(source.Handle, out var r)) return;
        var info = new DisplayInfo { Size = Marshal.SizeOf<DisplayInfo>() };
        if (!GetDisplay(MonitorFromWindow(source.Handle, 2), ref info)) return;
        usingFallback = false;
        settings = settings with
        {
            Monitor = info.Device, Right = rightAligned, Bottom = bottomAligned,
            X = (r.Left - info.Work.Left) / Scale, Y = (r.Top - info.Work.Top) / Scale
        };
        SavePreferences();
    }

    private void SavePreferences()
    {
        if (restoring || closed) return;
        settingsWindow?.Sync();
        settings = settings with { Locked = LockItem.IsChecked, ClickThrough = passThrough };
        try { settings.Write(WidgetSettings.FilePath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            WidgetLog.Error("save settings", e);
            MessageBox.Show("Pengaturan belum tersimpan. Periksa akses folder BatteryWidget di LocalAppData.",
                "Glance", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private bool lightMode;

    private bool ResolveTheme()
    {
        if (settings.FollowWindowsTheme)
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                if (key?.GetValue("AppsUseLightTheme") is int mode) return mode != 0;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                WidgetLog.Error("Windows app theme", e);
            }
        }
        return settings.Light;
    }

    private void WindowsThemeChanged()
    {
        if (closed || !settings.FollowWindowsTheme) return;
        bool light = ResolveTheme();
        if (light != lightMode) ApplyTheme(light);
    }

    private void ToggleWindowsTheme(object sender, RoutedEventArgs args) =>
        SetFollowWindows(WindowsThemeItem.IsChecked);

    private void SetFollowWindows(bool enabled)
    {
        settings = settings with { FollowWindowsTheme = enabled };
        ApplyTheme(ResolveTheme());
        SavePreferences();
    }

    private void ApplyTheme(bool light)
    {
        lightMode = light;
        Resources["Ink"] = lightMode ? Brushes.Black : Brushes.White;
        Resources["Muted"] = new SolidColorBrush(lightMode ? Color.FromRgb(51, 57, 68) : Color.FromArgb(230, 255, 255, 255));
        Resources["TrackBrush"] = new SolidColorBrush(lightMode ? Color.FromArgb(45, 0, 0, 0) : Color.FromArgb(56, 255, 255, 255));
        foreach (MenuItem option in ThemeMenu.Items)
        {
            if (option == WindowsThemeItem) continue;
            option.IsEnabled = !settings.FollowWindowsTheme;
            option.IsChecked = option.IsEnabled && (string)option.Tag == (lightMode ? "Light" : "Dark");
        }
        WindowsThemeItem.IsChecked = settings.FollowWindowsTheme;
        UpdateMenuTheme();
        ApplyTint();
        settingsWindow?.Sync();
    }

    private void ApplyAppearance()
    {
        Width = 320 * WidgetScale;
        Panel.LayoutTransform = new ScaleTransform(WidgetScale, WidgetScale);
        foreach (MenuItem option in SizeMenu.Items) option.IsChecked = (string)option.Tag == settings.Size.ToString();
        ApplyTheme(ResolveTheme());
        UpdateLayout();
        UpdateGlass();
        FitWindow();
        PositionPassControl();
    }

    private void ApplyTint()
    {
        byte alpha = glassReady && !passThrough ? (byte)(lightMode ? 190 : 152) : (byte)227;
        Panel.Background = new SolidColorBrush(lightMode
            ? Color.FromArgb(alpha, 245, 247, 252) : Color.FromArgb(alpha, 29, 33, 44));
    }

    private void ChangeSize(object sender, RoutedEventArgs args)
    {
        settings = settings with { Size = int.Parse((string)((MenuItem)sender).Tag) };
        ApplyAppearance();
        SavePreferences();
    }

    private void ChangeTheme(object sender, RoutedEventArgs args)
    {
        if (settings.FollowWindowsTheme) return;
        settings = settings with { Light = (string)((MenuItem)sender).Tag == "Light" };
        ApplyTheme(settings.Light);
        SavePreferences();
    }

    private void ChangeLogin(object sender, RoutedEventArgs args) => SetLogin(LoginItem.IsChecked);

    private bool SetLogin(bool enabled)
    {
        try
        {
            LoginStartup.Set(enabled);
            LoginItem.IsChecked = enabled;
            settingsWindow?.Sync();
            return true;
        }
        catch (Exception e)
        {
            LoginItem.IsChecked = !enabled;
            WidgetLog.Error("login setting", e);
            MessageBox.Show("Windows tidak dapat mengubah pengaturan startup. " + e.Message, "Glance");
            return false;
        }
    }

    private void ResetSettings(object sender, RoutedEventArgs args)
    {
        if (MessageBox.Show("Kembalikan ukuran, tema, posisi, dan preferensi awal serta matikan startup otomatis?",
            "Reset Glance", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            != MessageBoxResult.Yes) return;
        if (LoginItem.IsChecked && !SetLogin(false)) return;
        RestoreDefaults();
    }

    private void RestoreDefaults()
    {
        restoring = true;
        StopSnap();
        settings = new WidgetSettings();
        LockItem.IsChecked = false;
        if (passThrough) SetPassThrough(false);
        ApplyAppearance();
        RestorePlacement();
        restoring = false;
        SavePlacement();
    }
}
