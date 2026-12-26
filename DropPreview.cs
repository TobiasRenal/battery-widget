using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace BatteryWidget;

public partial class MainWindow
{
    private Window? previewWindow, previewOwner;
    private IntPtr previewHandle;
    private Bounds? previewRect;

    private void ShowDropPreview(Window moving)
    {
        var handle = new WindowInteropHelper(moving).Handle;
        if (!GetWindowRect(handle,out var rect) || !WorkArea(MonitorFromWindow(handle,2),out var work))
        {
            EndPreview(moving);
            return;
        }
        var scale = VisualTreeHelper.GetDpi(moving).DpiScaleX;
        var grid = new Pixel(SnapAxis(rect.Left,work.Left,work.Right-rect.Width,scale),
            SnapAxis(rect.Top,work.Top,work.Bottom-rect.Height,scale));
        var target = moving is ClockWindow or WeatherWindow
            ? DesktopSlot(moving,rect,work,grid,true)
            : ResolveDrop(moving == calendar,grid,preview:true);
        if (previewWindow != null && previewOwner != moving) EndPreview(previewOwner);
        if (previewRect is Bounds previous && previous.Left == target.X && previous.Top == target.Y
            && previous.Width == rect.Width && previous.Height == rect.Height) return;

        previewOwner = moving;
        previewRect = At(rect,target);
        if (previewWindow == null)
        {
            previewWindow = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, ResizeMode = ResizeMode.NoResize,
                ShowActivated = false, ShowInTaskbar = false, IsHitTestVisible = false, Background = Brushes.Transparent,
                Width = moving.Width, Height = moving.Height, Left = moving.Left, Top = moving.Top,
                Content = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(34,96,176,255)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(205,156,214,255)),
                    BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(24)
                }
            };
            previewHandle = new WindowInteropHelper(previewWindow).EnsureHandle();
            MakePassive(previewHandle);
            // The outline must never interrupt the active mouse capture.
            SetWindowLongW(previewHandle,ExtendedStyle,GetWindowLongW(previewHandle,ExtendedStyle) | 0x20);
            previewWindow.Show();
        }
        SetWindowPos(previewHandle,IntPtr.Zero,target.X,target.Y,rect.Width,rect.Height,0x10);
    }

    private void EndPreview(Window? moving)
    {
        if (moving != previewOwner) return;
        previewWindow?.Close();
        previewWindow = previewOwner = null;
        previewRect = null;
        previewHandle = IntPtr.Zero;
    }
}