using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BatteryWidget;

public partial class MainWindow
{
    [Flags]
    private enum Edge { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }
    private Edge edge;
    private Bounds resizeStart, resizeWork;
    private Pixel pointerStart;
    private bool resizing;
    private int initialSize;

    private void InitBatteryResize()
    {
        MouseEnter += (_, _) =>
        {
            UpdateResizeGrip();
            WidgetFeedback.Fade(ResizeGrip,.55,140);
        };
        MouseLeave += (_, _) => WidgetFeedback.Fade(ResizeGrip,0,180);
        PreviewMouseLeftButtonDown += ResizeStart;
        PreviewMouseMove += ResizeMove;
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!resizing) return;
            FinishResize();
            e.Handled = true;
        };
        LostMouseCapture += (_, _) => { if (resizing && !IsMouseCaptured) FinishResize(); };
        MouseLeave += (_, _) => { if (!resizing) Cursor = null; };
    }

    private void UpdateResizeGrip()
    {
        bool left = LockItem.IsChecked && rightAligned;
        bool top = LockItem.IsChecked && bottomAligned;
        ResizeGrip.HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        ResizeGrip.VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        ResizeGrip.RenderTransform = new ScaleTransform(left ? -1 : 1, top ? -1 : 1);
    }

    private Edge HitEdge(Point p)
    {
        if (hiding || dragging) return Edge.None;
        double dx = Math.Min(p.X, ActualWidth - p.X);
        double dy = Math.Min(p.Y, ActualHeight - p.Y);
        bool corner = dx <= 20 && dy <= 20;
        Edge result = Edge.None;
        if (corner || dx <= 8) result |= p.X < ActualWidth / 2 ? Edge.Left : Edge.Right;
        if (corner || dy <= 8) result |= p.Y < ActualHeight / 2 ? Edge.Top : Edge.Bottom;
        if (LockItem.IsChecked)
        {
            result &= ~(rightAligned ? Edge.Right : Edge.Left);
            result &= ~(bottomAligned ? Edge.Bottom : Edge.Top);
        }
        return result;
    }

    private void ResizeStart(object sender, MouseButtonEventArgs e)
    {
        if (source == null || !active || (edge = HitEdge(e.GetPosition(this))) == Edge.None) return;
        if (!GetCursorPos(out pointerStart) || !GetWindowRect(source.Handle, out resizeStart)
            || !WorkArea(MonitorFromWindow(source.Handle, 2), out resizeWork)) return;
        StopSnap();
        separationTimer.Stop();
        initialSize = settings.Size;
        resizing = CaptureMouse();
        e.Handled = resizing;
    }

    private void ResizeMove(object sender, MouseEventArgs e)
    {
        if (!resizing)
        {
            Cursor = HitEdge(e.GetPosition(this)) switch
            {
                Edge.Left or Edge.Right => Cursors.SizeWE,
                Edge.Top or Edge.Bottom => Cursors.SizeNS,
                (Edge.Left | Edge.Top) or (Edge.Right | Edge.Bottom) => Cursors.SizeNWSE,
                Edge.None => null,
                _ => Cursors.SizeNESW
            };
            return;
        }
        if (e.LeftButton != MouseButtonState.Pressed) { FinishResize(); return; }
        if (GetCursorPos(out var cursor)) ResizeBy(cursor.X - pointerStart.X, cursor.Y - pointerStart.Y);
        e.Handled = true;
    }

    private void ResizeBy(int dx, int dy)
    {
        int x = edge.HasFlag(Edge.Left) ? -dx : edge.HasFlag(Edge.Right) ? dx : 0;
        int y = edge.HasFlag(Edge.Top) ? -dy : edge.HasFlag(Edge.Bottom) ? dy : 0;
        double distance = (Math.Abs(x) >= Math.Abs(y) ? x : y) / Scale;
        int size = PresetForDrag(initialSize, settings.Size, distance);
        if (size == settings.Size) return;

        settings = settings with { Size = size };
        ApplyBatterySize();
        UpdateLayout();
        int width = (int)Math.Round(Width * Scale);
        int height = (int)Math.Round(Height * Scale);
        int margin = (int)Math.Round(12 * Scale);
        bool keepRight = edge.HasFlag(Edge.Left) || (!edge.HasFlag(Edge.Right) && rightAligned);
        bool keepBottom = edge.HasFlag(Edge.Top) || (!edge.HasFlag(Edge.Bottom) && bottomAligned);
        int left = keepRight ? resizeStart.Right - width : resizeStart.Left;
        int top = keepBottom ? resizeStart.Bottom - height : resizeStart.Top;
        MoveTo(Clamp(left, resizeWork.Left + margin, resizeWork.Right - width - margin),
               Clamp(top, resizeWork.Top + margin, resizeWork.Bottom - height - margin));
        UpdateGlass();
    }

    // Preset widths are 64 DIPs apart. Require 8 DIPs past each midpoint
    // before switching, including when reversing a drag.
    internal static int PresetForDrag(int initial, int current, double distance)
    {
        double width = initial * 3.2 + distance;
        if (width >= 352 + (current == 120 ? -8 : 8)) return 120;
        if (width <= 288 + (current == 80 ? 8 : -8)) return 80;
        return 100;
    }

    private void FinishResize()
    {
        resizing = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = null;
        if (closed) return;
        if (initialSize == settings.Size)
        {
            QueueSeparation(false);
            return;
        }
        if (LockItem.IsChecked) SavePlacement(userMove: true);
        else SnapToWorkArea(grid: false);
        QueueSeparation(false);
    }

    private void ApplyBatterySize()
    {
        foreach (MenuItem option in SizeMenu.Items)
            option.IsChecked = (string)option.Tag == settings.Size.ToString();
        double unit = WidgetSettings.RowHeight;
        double span = WidgetSettings.DoubleWidth;
        double width = settings.Size == 80 ? unit : span;
        double height = settings.Size == 120 ? span : unit;
        bool changed = Width != width || Height != height;
        Width = Panel.Width = width;
        Height = Panel.Height = height;
        LayoutBattery();
        if (changed && IsLoaded) WidgetFeedback.Reveal(Devices);
    }

    private void LayoutBattery()
    {
        int count = Devices.Children.Count;
        bool list = settings.Size == 120, grid = settings.Size == 80;
        bool overflow = count > (list ? 6 : 4);
        DeviceScroll.Margin = list ? new Thickness(16, 4, 16, 4) : new Thickness(10);
        DeviceScroll.HorizontalScrollBarVisibility = !list && !grid && overflow
            ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        DeviceScroll.VerticalScrollBarVisibility = (list || grid) && overflow
            ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        Devices.VerticalAlignment = list ? VerticalAlignment.Top : VerticalAlignment.Center;
        double available = Width - (list ? 34 : 22);
        if ((grid || list) && overflow) available -= SystemParameters.VerticalScrollBarWidth;
        int columns = list ? 1 : grid ? Math.Min(count, 2) : count;
        double cell = list ? available : Math.Floor(available / (grid ? 2 : 4));
        Devices.Width = cell * columns;
        for (int i = 0; i < count; i++)
            ((DeviceTile)Devices.Children[i]).SetLayout(settings.Size, cell, list ? 67 : grid ? 88 : 140, i == count - 1);
    }
}
