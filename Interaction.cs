using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BatteryWidget;

public partial class MainWindow
{
    private const int ShowKey = 0x3B01, PassKey = 0x3B02;
    private const int ExtendedStyle = -20, TransparentStyle = 0x20;
    private bool passThrough, hiding, dragging, bottomAligned, moving;

    private PassControl? passControl;
    private bool passShortcut, showShortcut;
    private Pixel cursorStart;
    private double gripX, gripY;
    private readonly Stopwatch snapClock = new();
    private Pixel snapFrom, snapTo;

    [StructLayout(LayoutKind.Sequential)]
    private struct Pixel
    {
        public int X, Y;
        public Pixel(int x, int y) { X = x; Y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Bounds Screen, Work; public int Flags; }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Bounds r);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Pixel pixel);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Pixel point, int flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
        int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr hwnd, int index);
    [DllImport("user32.dll", SetLastError = true)] private static extern int SetWindowLongW(IntPtr hwnd, int index, int style);

    private void StartInteraction(object sender, RoutedEventArgs args)
    {
        Loaded -= StartInteraction;
        if (source == null) return;
        const uint modifiers = 0x4007; // Ctrl, Alt, Shift, no key repeat
        showShortcut = RegisterHotKey(source.Handle, ShowKey, modifiers, 'B');
        if (!showShortcut) HideItem.InputGestureText = string.Empty;
        passShortcut = RegisterHotKey(source.Handle, PassKey, modifiers, 'P');
        if (!passShortcut) PassItem.InputGestureText = string.Empty;
        LocationChanged += (_, _) => PositionPassControl();
        PreviewMouseLeftButtonDown += BeginDrag;
        PreviewMouseLeftButtonUp += EndDrag;
        MouseMove += MoveDrag;
        LostMouseCapture += (_, _) => { if (!IsMouseCaptured) dragging = false; };
        MouseEnter += (_, _) => Highlight();
        MouseLeave += (_, _) => Highlight();
        ContextMenu.Opened += (_, _) => Highlight();
        ContextMenu.Closed += (_, _) => Highlight();
        SizeChanged += (_, _) => FitWindow();
        StateChanged += (_, _) => { if (WindowState != WindowState.Normal) StopSnap(); };
        FitWindow();
        FadeTo(IdleOpacity(), 340);
    }

    private void StopInteraction()
    {
        StopSnap();
        if (source == null) return;
        if (showShortcut) UnregisterHotKey(source.Handle, ShowKey);
        if (passShortcut) UnregisterHotKey(source.Handle, PassKey);
        ClosePassControl();
    }

    private double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    private static bool WorkArea(IntPtr monitor, out Bounds work)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        bool ok = GetMonitorInfoW(monitor, ref info);
        work = info.Work;
        return ok;
    }

    // Use physical coordinates throughout; the cursor may cross a DPI boundary.
    private void BeginDrag(object sender, MouseButtonEventArgs e)
    {
        if (source == null || LockItem.IsChecked || passThrough || hiding || !active) return;
        for (var item = e.OriginalSource as Visual; item != null; item = VisualTreeHelper.GetParent(item) as Visual)
            if (item is ScrollBar or Thumb or ButtonBase) return;
        if (!GetCursorPos(out cursorStart) || !GetWindowRect(source.Handle, out var r)) return;
        StopSnap();
        gripX = (cursorStart.X - r.Left) / Scale;
        gripY = (cursorStart.Y - r.Top) / Scale;
        dragging = CaptureMouse();
        e.Handled = dragging;
    }

    private void MoveDrag(object sender, MouseEventArgs e)
    {
        if (!dragging || source == null || !GetCursorPos(out var cursor)) return;
        if (e.LeftButton != MouseButtonState.Pressed) { ReleaseMouseCapture(); return; }
        DragTo(cursor);
    }

    private void DragTo(Pixel cursor)
    {
        if (source == null || !WorkArea(MonitorFromPoint(cursor, 2), out var work) ||
            !GetWindowRect(source.Handle, out var r)) return;
        rightAligned = bottomAligned = false;
        int x = cursor.X - (int)Math.Round(gripX * Scale);
        int y = cursor.Y - (int)Math.Round(gripY * Scale);
        // Let a drag span adjoining screens while the pointer crosses their shared edge.
        // The drop always settles on one monitor.
        if (x < work.Left || x + r.Width > work.Right)
        {
            int edge = x < work.Left ? work.Left - 1 : work.Right;
            if (WorkArea(MonitorFromPoint(new Pixel(edge, cursor.Y), 0), out var adjacent)
                && y >= adjacent.Top && y + r.Height <= adjacent.Bottom)
            {
                if (adjacent.Right == work.Left) work.Left = adjacent.Left;
                if (adjacent.Left == work.Right) work.Right = adjacent.Right;
            }
        }
        if (y < work.Top || y + r.Height > work.Bottom)
        {
            int edge = y < work.Top ? work.Top - 1 : work.Bottom;
            if (WorkArea(MonitorFromPoint(new Pixel(cursor.X, edge), 0), out var adjacent)
                && x >= adjacent.Left && x + r.Width <= adjacent.Right)
            {
                if (adjacent.Bottom == work.Top) work.Top = adjacent.Top;
                if (adjacent.Top == work.Bottom) work.Bottom = adjacent.Bottom;
            }
        }
        int left = Clamp(x, work.Left, work.Right - r.Width);
        int top = Clamp(y, work.Top, work.Bottom - r.Height);
        if (left != r.Left || top != r.Top) MoveTo(left, top);
    }

    private static int Clamp(int value, int min, int max) => Math.Clamp(value, min, Math.Max(min, max));

    internal static int SnapAxis(int value, int min, int max, double scale)
    {
        int margin = Math.Min((int)Math.Round(12 * scale), Math.Max(0, (max - min) / 2));
        int threshold = (int)Math.Round(32 * scale);
        if (value - min <= threshold && value - min <= max - value) return min + margin;
        if (max - value <= threshold) return Math.Max(min, max - margin);
        return Clamp(value, min, max);
    }

    private void EndDrag(object sender, MouseButtonEventArgs e)
    {
        if (!dragging || source == null) return;
        dragging = false;
        ReleaseMouseCapture();
        if (!GetCursorPos(out var cursor) || (cursor.X == cursorStart.X && cursor.Y == cursorStart.Y)) return;
        SnapToWorkArea();
    }

    private void SnapToWorkArea()
    {
        if (source == null || !GetWindowRect(source.Handle, out var r) || !WorkArea(MonitorFromWindow(source.Handle, 2), out var work)) return;
        int x = SnapAxis(r.Left, work.Left, work.Right - r.Width, Scale);
        int y = SnapAxis(r.Top, work.Top, work.Bottom - r.Height, Scale);
        rightAligned = x == work.Right - r.Width - (int)Math.Round(12 * Scale);
        bottomAligned = y == work.Bottom - r.Height - (int)Math.Round(12 * Scale);
        snapFrom = new Pixel(r.Left, r.Top);
        snapTo = new Pixel(x, y);
        if (!SystemParameters.ClientAreaAnimation || (x == r.Left && y == r.Top)) { MoveTo(x, y); SavePlacement(userMove: true); return; }
        snapClock.Restart();
        CompositionTarget.Rendering += SnapFrame;
    }

    private void SnapFrame(object? sender, EventArgs e)
    {
        double t = Math.Min(1, snapClock.Elapsed.TotalMilliseconds / 220);
        double eased = 1 - Math.Pow(1 - t, 3);
        MoveTo((int)Math.Round(snapFrom.X + (snapTo.X - snapFrom.X) * eased),
               (int)Math.Round(snapFrom.Y + (snapTo.Y - snapFrom.Y) * eased));
        if (t >= 1) { StopSnap(); FitWindow(); SavePlacement(userMove: true); }
    }

    private void StopSnap()
    {
        CompositionTarget.Rendering -= SnapFrame;
        snapClock.Reset();
    }

    private void MoveTo(int x, int y)
    {
        if (moving || source == null || closed) return;
        moving = true;
        try { SetWindowPos(source.Handle, IntPtr.Zero, x, y, 0, 0, 0x15); }
        finally { moving = false; }
    }

    private void FitWindow()
    {
        if (source == null || closed || moving || WindowState != WindowState.Normal || !IsVisible) return;
        if (!GetWindowRect(source.Handle, out var r) || !WorkArea(MonitorFromWindow(source.Handle, 2), out var work)) return;
        int x = Clamp(rightAligned ? work.Right - r.Width - (int)Math.Round(12 * Scale) : r.Left,
            work.Left, work.Right - r.Width);
        int y = Clamp(bottomAligned ? work.Bottom - r.Height - (int)Math.Round(12 * Scale) : r.Top,
            work.Top, work.Bottom - r.Height);
        if (x != r.Left || y != r.Top) MoveTo(x, y);
    }

    private void ToggleLock(object sender, RoutedEventArgs e)
    {
        StopSnap();
        SavePreferences();
    }
    private void TogglePass(object sender, RoutedEventArgs e) => SetPassThrough(PassItem.IsChecked);
    private void ToggleVisibility(object sender, RoutedEventArgs e) => ToggleWidget();

    // The transparent HWND cannot receive even a right click. Keep the escape
    // button on a separate owned window, above this widget only.
    private void PositionPassControl()
    {
        if (passControl == null || source == null || WindowState != WindowState.Normal) return;
        if (!GetWindowRect(source.Handle, out var r)) return;
        var handle = new System.Windows.Interop.WindowInteropHelper(passControl).EnsureHandle();
        int width = (int)Math.Round(passControl.Width * Scale);
        SetWindowPos(handle, IntPtr.Zero, r.Left + (r.Width - width) / 2,
            r.Top + (int)Math.Round(4 * Scale), 0, 0, 0x15);
    }

    private void SyncPassControl()
    {
        if (passControl == null) return;
        if (!active || hiding) { passControl.Hide(); return; }
        PositionPassControl();
        if (!passControl.IsVisible) passControl.Show();
        QueuePlacement();
    }

    private void ClosePassControl()
    {
        var control = passControl;
        passControl = null;
        control?.Close();
    }

    private void SetPassThrough(bool enable)
    {
        if (source == null || !PassItem.IsEnabled || closed) return;
        if (IsMouseCaptured) ReleaseMouseCapture();
        StopSnap();
        if (enable && passControl == null)
        {
            var control = new PassControl { Owner = this };
            control.SourceInitialized += (_, _) => MakePassive(new System.Windows.Interop.WindowInteropHelper(control).Handle);
            passControl = control;
            control.Closed += (_, _) =>
            {
                if (passControl != control) return;
                passControl = null;
                if (!closed) SetPassThrough(false);
            };
            SyncPassControl();
        }
        int style = GetWindowLongW(source.Handle, ExtendedStyle);
        SetWindowLongW(source.Handle, ExtendedStyle, enable ? style | TransparentStyle : style & ~TransparentStyle);
        passThrough = (GetWindowLongW(source.Handle, ExtendedStyle) & TransparentStyle) != 0;
        PassItem.IsChecked = passThrough;
        // Keep the separate blur surface from intercepting input to other apps.
        if (!passThrough) ClosePassControl();
        ApplyTint();
        SavePreferences();
        frost.Position(active && !passThrough);
        Highlight();
    }

    private static readonly DependencyProperty FadeProperty = DependencyProperty.Register(
        "Fade", typeof(double), typeof(MainWindow), new PropertyMetadata(0d, (d, e) =>
        {
            var window = (MainWindow)d;
            window.Panel.Opacity = (double)e.NewValue;
            window.frost.SetOpacity((double)e.NewValue);
        }));

    private double IdleOpacity() => !passThrough && (IsMouseOver || ContextMenu.IsOpen) ? 1 : .86;

    private void Highlight()
    {
        if (!hiding && active && !closed) FadeTo(IdleOpacity(), 180);
    }

    private void FadeTo(double target, int ms)
    {
        double from = (double)GetValue(FadeProperty);
        SetValue(FadeProperty, target);
        if (!SystemParameters.ClientAreaAnimation || from == target)
        {
            BeginAnimation(FadeProperty, null);
            if (hiding && target == 0) Hide();
            return;
        }
        var fade = DeviceTile.Ease(from, target, ms);
        if (target == 0) fade.Completed += (_, _) => { if (hiding && !closed) Hide(); };
        BeginAnimation(FadeProperty, fade);
    }

    private void ToggleWidget()
    {
        if (closed || !HideItem.IsEnabled) return;
        if (hiding || !IsVisible || WindowState == WindowState.Minimized)
        {
            hiding = false;
            if (!IsVisible) Show();
            WindowState = WindowState.Normal;
            FitWindow();
            SyncPassControl();
            PlaceOnDesktop();
            FadeTo(IdleOpacity(), 260);
        }
        else
        {
            StopSnap();
            if (IsMouseCaptured) ReleaseMouseCapture();
            ContextMenu.IsOpen = false;
            hiding = true;
            SyncPassControl();
            FadeTo(0, 230);
        }
    }
}
