using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace BatteryWidget;

public partial class MainWindow
{
    // A no-activate window can't rely on WPF mouse capture outside its process.
    // Observe button-down only while the menu is open, never consume the click.
    private delegate IntPtr MouseCallback(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookExW(int type, MouseCallback callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandleW(IntPtr name);

    private MouseCallback? menuCallback;
    private IntPtr menuHook, menuForeground;
    private int menuSession;

    private void WatchMenu()
    {
        StopWatchingMenu();
        menuForeground = GetForegroundWindow();
        menuCallback = ObserveMenuClick;
        menuHook = SetWindowsHookExW(14, menuCallback, GetModuleHandleW(IntPtr.Zero), 0);
        if (menuHook == IntPtr.Zero)
            WidgetLog.Error("outside menu click", new System.ComponentModel.Win32Exception());
    }

    private void StopWatchingMenu()
    {
        menuSession++;
        if (menuHook != IntPtr.Zero) UnhookWindowsHookEx(menuHook);
        menuHook = IntPtr.Zero;
        menuCallback = null;
    }

    private IntPtr ObserveMenuClick(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0 && (int)message is 0x201 or 0x204 or 0x207 or 0x20B)
        {
            var point = Marshal.PtrToStructure<Pixel>(data);
            int session = menuSession;
            Dispatcher.InvokeAsync(() =>
            {
                if (session != menuSession || desktopStopped || !ContextMenu.IsOpen) return;
                if (!InsidePopup(ContextMenu, point) && !InsideSubmenu(ContextMenu, point))
                    ContextMenu.IsOpen = false;
            }, DispatcherPriority.Input);
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private static bool InsidePopup(Visual visual, Pixel point) =>
        PresentationSource.FromVisual(visual) is HwndSource popup &&
        GetWindowRect(popup.Handle, out var bounds) &&
        point.X >= bounds.Left && point.X < bounds.Right &&
        point.Y >= bounds.Top && point.Y < bounds.Bottom;

    private static bool InsideSubmenu(ItemsControl parent, Pixel point)
    {
        foreach (var option in parent.Items)
        {
            if (option is not MenuItem { IsSubmenuOpen: true } item) continue;
            if (item.Template.FindName("PART_Popup", item) is System.Windows.Controls.Primitives.Popup
                { IsOpen: true, Child: Visual content } && InsidePopup(content, point)) return true;
            if (InsideSubmenu(item, point)) return true;
        }
        return false;
    }

    private void CheckMenuFocus()
    {
        if (ContextMenu.IsOpen && GetForegroundWindow() != menuForeground)
            ContextMenu.IsOpen = false;
    }
}
