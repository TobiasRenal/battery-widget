using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.System;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace BatteryWidget;

internal sealed class Frost : IDisposable
{
    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICompositorDesktopInterop
    {
        void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool top, out IntPtr result);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Options { public int Size, Thread, Apartment; }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(Options options, out IntPtr controller);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int key, ref int value, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int ex, string type, string title, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
        int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    private IntPtr host, foreground;
    internal IntPtr Handle => host;


    internal void SetOpacity(double value)
    {
        if (layer != null) layer.Opacity = (float)value;
    }

    internal void Position(bool show)
    {
        if (host == IntPtr.Zero || target == null) return;

        if (!show) { ShowWindow(host, 0); return; }
        if (!GetWindowRect(foreground, out var r)) return;
        SetWindowPos(host, foreground, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, 0x0050);
    }

    private DispatcherQueueController? queue;
    private Compositor? compositor;
    private DesktopWindowTarget? target;
    private SpriteVisual? layer;
    private CompositionRoundedRectangleGeometry? bounds;
    private CompositionGeometricClip? clip;
    private CompositionBackdropBrush? brush;

    internal bool Attach(IntPtr hwnd)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return false;
        if (DispatcherQueue.GetForCurrentThread() == null)
        {
            var options = new Options { Size = 12, Thread = 2, Apartment = 2 };
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out var raw));
            try { queue = MarshalInterface<DispatcherQueueController>.FromAbi(raw); }
            finally { Marshal.Release(raw); }
        }
        // Non-activating, click-through composition surface immediately behind WPF.
        foreground = hwnd;
        host = CreateWindowEx(0x082000A0, "STATIC", "", 0x80000000, 0, 0, 1, 1,
            IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (host == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        hwnd = host;
        int enabled = 1;
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(hwnd, 17, ref enabled, 4));
        compositor = new Compositor();
        compositor.As<ICompositorDesktopInterop>().CreateDesktopWindowTarget(hwnd, false, out var result);
        try { target = MarshalInterface<DesktopWindowTarget>.FromAbi(result); }
        finally { Marshal.Release(result); }
        bounds = compositor.CreateRoundedRectangleGeometry();
        clip = compositor.CreateGeometricClip(bounds);
        layer = compositor.CreateSpriteVisual();
        brush = compositor.CreateHostBackdropBrush();
        layer.Brush = brush;
        layer.Clip = clip;
        target.Root = layer;
        return true;
    }

    internal void Resize(double width, double height, double radius, double scale)
    {
        if (layer == null || bounds == null) return;
        var size = new Vector2((float)Math.Round(width * scale), (float)Math.Round(height * scale));
        if (size == layer.Size) return;
        bounds.CornerRadius = new Vector2((float)(radius * scale));
        bounds.Size = layer.Size = size;

    }

    private bool disposed;

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        // The backdrop has its own HWND and can outlive the WPF popup.
        var window = host;
        host = IntPtr.Zero;
        if (window != IntPtr.Zero) ShowWindow(window, 0);
        try { target?.Dispose(); }
        finally
        {
            target = null;
            if (window != IntPtr.Zero) DestroyWindow(window);
        }
        layer?.Dispose();
        layer = null;
        brush?.Dispose();
        clip?.Dispose();
        bounds?.Dispose();
        compositor?.Dispose();
        if (queue != null) _ = queue.ShutdownQueueAsync();
    }
}





