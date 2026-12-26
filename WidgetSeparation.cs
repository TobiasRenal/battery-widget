using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace BatteryWidget;

public partial class MainWindow
{
    private readonly DispatcherTimer separationTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool resizeCalendar;
    private Pixel? dragOrigin;

    private static Bounds At(Bounds size, Pixel point) => new()
    {
        Left = point.X, Top = point.Y, Right = point.X + size.Width, Bottom = point.Y + size.Height
    };

    private static bool TooClose(Bounds a, Bounds b, int gap) =>
        a.Left < b.Right + gap && b.Left < a.Right + gap &&
        a.Top < b.Bottom + gap && b.Top < a.Bottom + gap;

    internal static Pixel? FreeSlot(Bounds anchor, Bounds other, Bounds work, int gap, bool horizontal = false)
    {
        int left = work.Left + gap, top = work.Top + gap;
        int right = work.Right - other.Width - gap, bottom = work.Bottom - other.Height - gap;
        if (right < left || bottom < top) return null;
        int x = Clamp(other.Left, left, right), y = Clamp(other.Top, top, bottom);
        int below = anchor.Bottom + gap, above = anchor.Top - gap - other.Height;
        bool preferBelow = anchor.Top <= top || anchor.Top + anchor.Bottom <= other.Top + other.Bottom;
        Pixel? vertical = below <= bottom && (preferBelow || above < top) ? new Pixel(x, below)
            : above >= top ? new Pixel(x, above) : null;
        int east = anchor.Right + gap, west = anchor.Left - gap - other.Width;
        // Near either edge, put the displaced widget toward the center of the monitor.
        bool preferEast = horizontal ? anchor.Left - work.Left <= work.Right - anchor.Right
            : other.Left >= anchor.Left;
        Pixel? side = east <= right && (preferEast || west < left) ? new Pixel(east, y)
            : west >= left ? new Pixel(west, y) : null;
        return horizontal ? side ?? vertical : vertical ?? side;
    }

    // If neither widget fits around the other in the center, shift both just
    // enough to create one contiguous slot while keeping the requested order.
    private static (Pixel First, Pixel Second)? Pack(Bounds first, Bounds second, Bounds work, int gap, bool horizontal = false)
    {
        bool fitsAcross = first.Width + second.Width + 3 * gap <= work.Width;
        bool vertical = first.Height + second.Height + 3 * gap <= work.Height && !(horizontal && fitsAcross);
        if (!vertical && !fitsAcross) return null;
        int minX = work.Left + gap, minY = work.Top + gap;
        int maxX = work.Right - gap, maxY = work.Bottom - gap;
        if (Math.Max(first.Width, second.Width) > maxX - minX ||
            Math.Max(first.Height, second.Height) > maxY - minY) return null;
        var a = new Pixel(Clamp(first.Left, minX, maxX - first.Width), Clamp(first.Top, minY, maxY - first.Height));
        var b = new Pixel(Clamp(second.Left, minX, maxX - second.Width), Clamp(second.Top, minY, maxY - second.Height));
        if (vertical)
        {
            int top = maxY - first.Height - gap - second.Height;
            if (first.Top <= second.Top) { a.Y = Math.Min(a.Y, top); b.Y = a.Y + first.Height + gap; }
            else { b.Y = Math.Min(b.Y, top); a.Y = b.Y + second.Height + gap; }
        }
        else
        {
            int left = maxX - first.Width - gap - second.Width;
            if (first.Left <= second.Left) { a.X = Math.Min(a.X, left); b.X = a.X + first.Width + gap; }
            else { b.X = Math.Min(b.X, left); a.X = b.X + second.Width + gap; }
        }
        return (a, b);
    }

    private bool Pair(bool calendarFirst, out Bounds first, out Bounds second, out Bounds work)
    {
        first = second = work = default;
        if (closed || desktopStopped || hiding || !active || source == null ||
            calendar is not { IsVisible: true } view) return false;
        var a = source.Handle;
        var b = new WindowInteropHelper(view).Handle;
        if (calendarFirst) (a, b) = (b, a);
        var monitor = MonitorFromWindow(a, 2);
        return monitor == MonitorFromWindow(b, 2) && WorkArea(monitor, out work)
            && GetWindowRect(a, out first) && GetWindowRect(b, out second);
    }

    private void SlideWidget(bool isCalendar, Pixel point, Bounds rect, Bounds work)
    {
        if (isCalendar) calendar?.Motion.Slide(point, rect, work);
        else SlideBattery(point, rect, work);
    }

    private void BeginSeparation(bool calendarFirst)
    {
        CancelSeparation();
        if (!Pair(calendarFirst, out var first, out _, out _)) return;
        dragOrigin = new Pixel(first.Left, first.Top);
        if (calendarFirst) StopSnap();
        else calendar!.Motion.Stop();
    }

    private void CancelSeparation()
    {
        separationTimer.Stop();
        dragOrigin = null;
    }

    private bool NeighborLocked(bool calendarFirst) =>
        calendarFirst ? LockItem.IsChecked : settings.CalendarLocked;


    // Compare raw edges before grid rounding can turn a near miss into a collision.
    private static Pixel? Dock(Bounds moving, Bounds neighbor, Bounds work, Pixel grid,
        int gap, int radius, int overlapX, int overlapY)
    {
        int left = work.Left + gap, right = work.Right - gap - moving.Width;
        int top = work.Top + gap, bottom = work.Bottom - gap - moving.Height;
        if (right < left || bottom < top) return null;

        int Align(int raw, int start, int end, int fallback)
        {
            // Keep a shared grid edge when the two widths differ by only a few pixels.
            if ((fallback == start || fallback == end) && Math.Abs(raw - fallback) <= radius) return fallback;
            int edge = Math.Abs(raw - start) <= Math.Abs(raw - end) ? start : end;
            return Math.Abs(raw - edge) <= radius ? edge : fallback;
        }

        Pixel? best = null;
        int distance = int.MaxValue;
        void Consider(int x, int y, int delta)
        {
            if (x < left || x > right || y < top || y > bottom || delta >= distance) return;
            if (delta > radius && !TooClose(moving, neighbor, gap)) return;
            best = new Pixel(x, y);
            distance = delta;
        }

        if (4 * overlapX >= Math.Min(moving.Width, neighbor.Width))
        {
            int x = Clamp(Align(moving.Left, neighbor.Left, neighbor.Right - moving.Width, grid.X), left, right);
            int y = moving.Top + moving.Bottom < neighbor.Top + neighbor.Bottom
                ? neighbor.Top - gap - moving.Height : neighbor.Bottom + gap;
            Consider(x, y, Math.Abs(y - moving.Top));
        }
        if (4 * overlapY >= Math.Min(moving.Height, neighbor.Height))
        {
            int y = Clamp(Align(moving.Top, neighbor.Top, neighbor.Bottom - moving.Height, grid.Y), top, bottom);
            int x = moving.Left + moving.Right < neighbor.Left + neighbor.Right
                ? neighbor.Left - gap - moving.Width : neighbor.Right + gap;
            Consider(x, y, Math.Abs(x - moving.Left));
        }
        return best;
    }

    private Pixel ResolveDrop(bool calendarFirst, Pixel requested, bool preview = false)
    {
        if (!preview) QueueCardFit();
        Window? moving = calendarFirst ? calendar : this;
        foreach (Window? neighbor in new Window?[] { clockView, weatherView })
        {
            if (neighbor is not { IsVisible: true } || moving == null) continue;
            var hwnd = new WindowInteropHelper(moving).Handle;
            var forecast = new WindowInteropHelper(neighbor).Handle;
            if (GetWindowRect(hwnd, out var raw) && GetWindowRect(forecast, out var weatherBounds)
                && MonitorFromWindow(hwnd, 2) == MonitorFromWindow(forecast, 2)
                && TooClose(raw, weatherBounds, (int)Math.Round(61 * Scale))
                && WorkArea(MonitorFromWindow(hwnd, 2), out var area))
            {
                var slot = DesktopSlot(moving, raw, area, requested, true);
                if (slot.X != requested.X || slot.Y != requested.Y)
                {
                    if (!preview) CancelSeparation();
                    return slot;
                }
            }
        }
        if (!Pair(calendarFirst, out var first, out var other, out var work))
        {
            if (!preview) CancelSeparation();
            return requested;
        }
        var origin = dragOrigin;
        if (!preview) CancelSeparation();
        bool horizontal = origin is Pixel start &&
            Math.Abs(first.Left - start.X) > Math.Abs(first.Top - start.Y) + 5 * Scale;
        var anchor = At(first, requested);
        int gap = (int)Math.Round(12 * Scale);
        bool locked = NeighborLocked(calendarFirst);
        int overlapX = Math.Min(first.Right, other.Right) - Math.Max(first.Left, other.Left);
        int overlapY = Math.Min(first.Bottom, other.Bottom) - Math.Max(first.Top, other.Top);
        bool deepOverlap = 2 * overlapX >= Math.Min(first.Width, other.Width) &&
            2 * overlapY >= Math.Min(first.Height, other.Height);
        bool push = !locked && (!origin.HasValue || deepOverlap);
        if (!deepOverlap && origin.HasValue &&
            Dock(first, other, work, requested, gap, (int)Math.Round(48 * Scale), overlapX, overlapY) is Pixel dock)
            return dock;

        if (TooClose(anchor, other, gap))
        {
            if (push && FreeSlot(anchor, other, work, gap, horizontal) is Pixel destination)
            {
                if (!preview) SlideWidget(!calendarFirst, destination, other, work);
                return requested;
            }
            // Preserve a locked neighbor or return the dragged widget to the free side.
            if (FreeSlot(other, anchor, work, gap, horizontal) is Pixel fallback) requested = fallback;
            else if (!locked && Pack(anchor, other, work, gap, horizontal) is { } pair)
            {
                if (!preview) SlideWidget(!calendarFirst, pair.Second, other, work);
                return pair.First;
            }
        }
        return requested;
    }

    // Wait for SizeToContent and device-list animations to settle before rearranging.
    private void QueueSeparation(bool calendarFirst)
    {
        QueueCardFit();
        if (closed || resizing || calendar == null || dragOrigin.HasValue || dragging) return;
        resizeCalendar = calendarFirst;
        separationTimer.Stop();
        separationTimer.Start();
    }

    private void CheckSeparation(object? sender, EventArgs e)
    {
        separationTimer.Stop();
        bool firstCalendar = resizeCalendar;
        if (dragOrigin.HasValue || dragging || !Pair(firstCalendar, out var first, out var other, out var work)) return;
        int gap = (int)Math.Round(12 * Scale);
        if (!TooClose(first, other, gap)) return;
        bool horizontal = Math.Abs(first.Left + first.Right - other.Left - other.Right)
            > Math.Abs(first.Top + first.Bottom - other.Top - other.Bottom);
        if (!NeighborLocked(firstCalendar) && FreeSlot(first, other, work, gap, horizontal) is Pixel next)
            SlideWidget(!firstCalendar, next, other, work);
        else if (!NeighborLocked(!firstCalendar) && FreeSlot(other, first, work, gap, horizontal) is Pixel fallback)
            SlideWidget(firstCalendar, fallback, first, work);
        else if (!LockItem.IsChecked && !settings.CalendarLocked && Pack(first, other, work, gap, horizontal) is { } pair)
        {
            SlideWidget(firstCalendar, pair.First, first, work);
            SlideWidget(!firstCalendar, pair.Second, other, work);
        }
    }
}
