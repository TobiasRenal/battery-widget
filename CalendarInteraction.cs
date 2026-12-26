using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace BatteryWidget;

public partial class CalendarWindow
{
    internal MainWindow.WidgetMotion Motion { get; }
    private bool menuActive;

    private static readonly DependencyProperty FadeProperty = DependencyProperty.Register(
        "Fade", typeof(double), typeof(CalendarWindow), new PropertyMetadata(0d, (d, e) =>
        {
            var view = (CalendarWindow)d;
            view.Surface.Opacity = (double)e.NewValue;
            view.UpdateBlurOpacity();
        }));

    private void InitHover()
    {
        WidgetFeedback.Attach(this, Surface.Child);
        Surface.Opacity = 0;
        Loaded += (_, _) => Highlight(340);
        MouseEnter += (_, _) => Highlight();
        MouseLeave += (_, _) => Highlight();
        host.ContextMenu.Closed += MenuDismissed;
        Closed += (_, _) => host.ContextMenu.Closed -= MenuDismissed;
    }

    private void MenuDismissed(object sender, RoutedEventArgs e)
    {
        if (!menuActive) return;
        menuActive = false;
        Highlight();
    }

    internal void Highlight(int ms = 180)
    {
        double target = IsMouseOver || menuActive || IsMouseCaptured ? 1 : .86;
        double from = (double)GetValue(FadeProperty);
        SetValue(FadeProperty, target);
        BeginAnimation(FadeProperty, SystemParameters.ClientAreaAnimation && from != target
            ? DeviceTile.Ease(from, target, ms) : null);
    }
}

public partial class MainWindow
{
    // Keep the native coordinates and work-area rules shared with the battery widget.
    internal sealed partial class WidgetMotion
    {
        private readonly MainWindow host;
        private readonly Window view;
        private bool Standalone => view is not CalendarWindow;
        internal bool Busy => dragging || slide.Running;
        private readonly WidgetSlide slide;
        private IntPtr handle;
        private Pixel start;
        private double gripX, gripY;
        private bool dragging, movedDuringDrag;
        internal bool Right { get; private set; }
        internal bool Bottom { get; private set; }
        private double Scale => VisualTreeHelper.GetDpi(view).DpiScaleX;

        internal WidgetMotion(MainWindow host, Window view)
        {
            this.host = host;
            this.view = view;
            if (Standalone) AddResizeGrip();
            slide = new WidgetSlide(Place, () =>
            {
                if (view is CalendarWindow calendar) host.SaveCalendarPosition(calendar);
                else if (view is ClockWindow) host.SaveClockPosition();
                else host.SaveWeatherPosition();
                host.QueueCardFit();
            });
            Right = !Standalone && host.settings.CalendarRight;
            Bottom = !Standalone && host.settings.CalendarBottom;
            view.SourceInitialized += (_, _) => handle = new WindowInteropHelper(view).Handle;
            view.PreviewMouseLeftButtonDown += Begin;
            view.MouseMove += Move;
            view.PreviewMouseLeftButtonUp += End;
            view.LostMouseCapture += (_, _) => { if (dragging && !view.IsMouseCaptured) Finish(); };
            view.Closed += (_, _) => { handle = IntPtr.Zero; dragging = false; Stop(); };
        }

        private void Begin(object sender, MouseButtonEventArgs e)
        {
            if (handle == IntPtr.Zero) return;
            if (Standalone && BeginCardResize(e)) return;
            if (!host.editing && host.PositionLocked(view)) return;
            for (var part = e.OriginalSource as Visual; part != null; part = VisualTreeHelper.GetParent(part) as Visual)
                if (part is ButtonBase or ScrollBar or Thumb) return;
            if (!GetCursorPos(out start) || !GetWindowRect(handle, out var rect)) return;
            Stop();
            gripX = (start.X - rect.Left) / Scale;
            gripY = (start.Y - rect.Top) / Scale;
            movedDuringDrag = false;
            dragging = view.CaptureMouse();
            if (dragging && !Standalone) host.BeginSeparation(true);
            e.Handled = dragging;
        }

        private void Move(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            if (e.LeftButton != MouseButtonState.Pressed) { Finish(); return; }
            if (!GetCursorPos(out var cursor) || !WorkArea(MonitorFromPoint(cursor, 2), out var work)
                || !GetWindowRect(handle, out var rect)) return;
            if (sizing)
            {
                ResizeCard(cursor);
                return;
            }
            var point = DragPosition(cursor, work, rect,
                cursor.X - (int)Math.Round(gripX * Scale), cursor.Y - (int)Math.Round(gripY * Scale));
            if (point.X == rect.Left && point.Y == rect.Top) return;
            movedDuringDrag = true;
            Place(point);
            host.ShowDropPreview(view);
        }

        private void End(object sender, MouseButtonEventArgs e)
        {
            if (dragging) Finish();
        }

        private void Finish()
        {
            dragging = false;
            host.EndPreview(view);
            if (view.IsMouseCaptured) view.ReleaseMouseCapture();
            if (sizing)
            {
                sizing = false;
                view.Cursor = null;
                Fit();
                return;
            }
            if (view is CalendarWindow calendar) calendar.Highlight();
            if (movedDuringDrag) Settle(true);
            else if (!Standalone) host.CancelSeparation();
        }

        internal void Fit()
        {
            if (!dragging && !slide.Running)
            {
                Settle(false);
                if (Standalone) host.QueueCardFit();
                else host.QueueSeparation(true);
            }
        }

        private void Settle(bool drop)
        {
            if (!view.IsVisible || handle == IntPtr.Zero || !GetWindowRect(handle, out var rect)
                || !WorkArea(MonitorFromWindow(handle, 2), out var work)) return;
            int maxX = work.Right - rect.Width, maxY = work.Bottom - rect.Height;
            var to = new Pixel(SnapAxis(!drop && Right ? maxX : rect.Left, work.Left, maxX, Scale, drop),
                           SnapAxis(!drop && Bottom ? maxY : rect.Top, work.Top, maxY, Scale, drop));
            if (drop) to = Standalone ? host.DesktopSlot(view, rect, work, to, true) : host.ResolveDrop(true, to);
            else if (view is ClockWindow && !host.PositionLocked(view))
                to = host.DesktopSlot(view, rect, work, to, false);
            Slide(to, rect, work, drop, gridDrop: drop);
        }

        internal void Slide(Pixel target, Bounds rect, Bounds work, bool drop = true, bool gridDrop = false)
        {
            int margin = (int)Math.Round(12 * Scale);
            Right = target.X == work.Right - rect.Width - margin;
            Bottom = target.Y == work.Bottom - rect.Height - margin;
            if (drop) slide.Go(rect, target, gridDrop);
            else if (rect.Left != target.X || rect.Top != target.Y) Place(target);
        }

        private void Place(Pixel point) => SetWindowPos(handle, IntPtr.Zero, point.X, point.Y, 0, 0, 0x15);

        internal void Stop() => slide.Stop();
    }
}
