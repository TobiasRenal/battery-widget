using System;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace BatteryWidget;

public partial class MainWindow
{
    private const int TrayMessage = 0x8000 + 42;
    private static readonly int TaskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private readonly DispatcherTimer shellRetry = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer settle = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private IntPtr trayIcon, desktop, foregroundHook;
    private ForegroundChanged? onForeground;
    private HwndSource? trayOwner;
    private bool trayReady, desktopStopped;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessageW(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string name, string? title);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    private delegate void ForegroundChanged(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module,
        ForegroundChanged callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);

    internal static void MakePassive(IntPtr hwnd)
    {
        const int toolWindow = 0x80, noActivate = 0x08000000, appWindow = 0x40000;
        int style = GetWindowLongW(hwnd, ExtendedStyle);
        SetWindowLongW(hwnd, ExtendedStyle, (style | toolWindow | noActivate) & ~appWindow);
    }

    private static IntPtr DesktopSurface()
    {
        foreach (var name in new[] { "Progman", "WorkerW" })
        {
            var candidate = IntPtr.Zero;
            while ((candidate = FindWindowExW(IntPtr.Zero, candidate, name, null)) != IntPtr.Zero)
                if (IsWindowVisible(candidate) &&
                    FindWindowExW(candidate, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    return candidate;
        }
        return IntPtr.Zero;
    }

    private void StartDesktop()
    {
        if (source == null) return;
        // A hidden top-level owner receives tray events even when the widget is hidden.
        trayOwner = new HwndSource(new HwndSourceParameters("BatteryWidget.Tray")
        {
            WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80,
            Width = 0, Height = 0
        });
        trayOwner.AddHook(TrayHook);
        trayIcon = CreateBatteryIcon();
        shellRetry.Tick += (_, _) => ConnectShell();
        settle.Tick += (_, _) => { settle.Stop(); PlaceOnDesktop(); };
        onForeground = (_, _, _, _, _, _, _) =>
        {
            if (!desktopStopped) Dispatcher.InvokeAsync(QueuePlacement);
        };
        // EVENT_SYSTEM_FOREGROUND, out of context, skip our own process.
        foregroundHook = SetWinEventHook(3, 3, IntPtr.Zero, onForeground, 0, 0, 2);
        IsVisibleChanged += (_, _) => QueuePlacement();
        StateChanged += (_, _) => QueuePlacement();
        ConnectShell();
    }

    private void ConnectShell()
    {
        if (desktopStopped || trayOwner == null) return;
        desktop = DesktopSurface();
        if (!trayReady)
        {
            var data = TrayData();
            trayReady = Shell_NotifyIconW(0, ref data) || Shell_NotifyIconW(1, ref data);
            if (trayReady)
            {
                data.Version = 4;
                versionFour = Shell_NotifyIconW(4, ref data);
            }
        }
        HideItem.IsEnabled = showShortcut || trayReady;
        if (!trayReady || desktop == IntPtr.Zero || foregroundHook == IntPtr.Zero) shellRetry.Start();
        else shellRetry.Stop();
        PlaceOnDesktop();
        QueuePlacement();
    }

    private void QueuePlacement()
    {
        if (desktopStopped || !IsVisible) return;
        settle.Stop();
        settle.Start();
    }

    private void PlaceOnDesktop()
    {
        if (desktopStopped || source == null || !IsVisible || hiding || !active) return;
        if (!IsWindow(desktop))
        {
            desktop = DesktopSurface();
            if (desktop == IntPtr.Zero) { shellRetry.Start(); return; }
        }
        // Insert immediately above Explorer's desktop. Never reparent into Explorer:
        // its restart must not destroy our layered WPF window or its blur surface.
        var hwnd = source.Handle;
        var after = GetWindow(desktop, 3); // GW_HWNDPREV
        var control = passControl == null ? IntPtr.Zero : new WindowInteropHelper(passControl).Handle;
        while (after != IntPtr.Zero && (after == frost.Handle || after == control || !IsWindowVisible(after)))
            after = GetWindow(after, 3);
        if (after != hwnd)
        {
            const int topmost = 8;
            bool desktopRaised = GetForegroundWindow() == desktop &&
                (after == IntPtr.Zero || (GetWindowLongW(after, ExtendedStyle) & topmost) != 0);
            if (desktopRaised)
            {
                // Explorer can ignore HWND_TOP during Show Desktop. Crossing the
                // band boundary and returning immediately places us above Progman
                // without keeping the widget above normal apps or taking focus.
                try { SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13); }
                finally { SetWindowPos(hwnd, new IntPtr(-2), 0, 0, 0, 0, 0x13); }
            }
            else InsertBelow(hwnd, after);
        }
        if (control != IntPtr.Zero && IsWindowVisible(control))
        {
            var above = GetWindow(hwnd, 3);
            if (above != control) InsertBelow(control, above);
        }
        if (!passThrough && GetWindow(hwnd, 2) != frost.Handle) frost.Position(true);
    }

    private static void InsertBelow(IntPtr hwnd, IntPtr anchor)
    {
        // Show Desktop can leave the topmost taskbar directly above Explorer.
        // Inserting after it would promote the widget into the topmost band.
        const int topmost = 8;
        if (anchor != IntPtr.Zero && (GetWindowLongW(anchor, ExtendedStyle) & topmost) != 0)
            anchor = IntPtr.Zero; // top of the normal band
        SetWindowPos(hwnd, anchor, 0, 0, 0, 0, 0x13);
    }

    private void StopDesktop()
    {
        desktopStopped = true;
        if (trayMenu != null) trayMenu.IsOpen = false;
        shellRetry.Stop();
        settle.Stop();
        if (foregroundHook != IntPtr.Zero) UnhookWinEvent(foregroundHook);
        if (trayOwner != null)
        {
            var data = TrayData();
            Shell_NotifyIconW(2, ref data);
            trayOwner.RemoveHook(TrayHook);
            trayOwner.Dispose();
            trayOwner = null;
        }
        if (trayIcon != IntPtr.Zero) DestroyIcon(trayIcon);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIcon
    {
        public uint Size;
        public IntPtr Window;
        public uint Id, Flags, Callback;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
        public uint InfoFlags;
        public Guid Guid;
        public IntPtr BalloonIcon;
    }
    private bool versionFour;

    [DllImport("shell32.dll", ExactSpelling = true)] private static extern bool Shell_NotifyIconW(uint message, ref NotifyIcon data);
    [DllImport("user32.dll")] private static extern IntPtr CreateIconFromResourceEx(byte[] bits, uint size,
        bool icon, uint version, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);

    private NotifyIcon TrayData() => new()
    {
        Size = (uint)Marshal.SizeOf<NotifyIcon>(), Window = trayOwner!.Handle, Id = 1,
        Flags = 0x87, Callback = TrayMessage, Icon = trayIcon,
        Tip = "Battery Widget", Info = "", Title = ""
    };

    private static IntPtr CreateBatteryIcon()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var green = new SolidColorBrush(Color.FromRgb(48, 209, 88));
            dc.DrawRoundedRectangle(green, null, new Rect(1, 6, 27, 20), 4, 4);
            dc.DrawRoundedRectangle(green, null, new Rect(29, 12, 3, 8), 1, 1);
            dc.DrawGeometry(Brushes.Black, null, Geometry.Parse("M17,7 L8,17 H14 L12,25 L21,14 H15 Z"));
        }
        var image = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        var bytes = stream.ToArray();
        return CreateIconFromResourceEx(bytes, (uint)bytes.Length, true, 0x30000, 32, 32, 0);
    }

    private IntPtr TrayHook(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (desktopStopped) return IntPtr.Zero;
        if (message == TaskbarCreated && message != 0)
        {
            trayReady = false;
            ConnectShell();
        }
        if (message != TrayMessage) return IntPtr.Zero;
        handled = true;
        int action = (int)(l.ToInt64() & 0xffff);
        if (versionFour ? action is 0x400 or 0x401 : action == 0x202)
            Dispatcher.InvokeAsync(ToggleWidget);
        else if (versionFour ? action == 0x7B : action == 0x205)
        {
            ShowTrayMenu(hwnd);
        }
        return IntPtr.Zero;
    }

    private ContextMenu? trayMenu;

    private void ShowTrayMenu(IntPtr hwnd)
    {
        if (trayMenu?.IsOpen == true) { trayMenu.IsOpen = false; return; }
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        trayMenu = menu;
        var toggle = new MenuItem { Header = hiding || !IsVisible ? "Tampilkan widget" : "Sembunyikan widget" };
        toggle.Click += (_, _) => ToggleWidget();
        menu.Items.Add(toggle);
        if (passThrough)
        {
            var restore = new MenuItem { Header = "Matikan klik tembus" };
            restore.Click += (_, _) => SetPassThrough(false);
            menu.Items.Add(restore);
        }
        menu.Items.Add(new Separator());
        var exit = new MenuItem { Header = "Keluar dari Battery Widget" };
        exit.Click += (_, _) => Dispatcher.InvokeAsync(Close);
        menu.Items.Add(exit);
        menu.Closed += (_, _) => { if (trayMenu == menu) trayMenu = null; };
        SetForegroundWindow(hwnd);
        menu.IsOpen = true;
    }
}

