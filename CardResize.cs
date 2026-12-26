using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BatteryWidget;

public partial class MainWindow
{
    internal sealed partial class WidgetMotion
    {
        private bool sizing;
        private int initialPreset;
        private double resizeScale;
        private Bounds resizeOrigin, resizeArea;

        private void AddResizeGrip()
        {
            var content = (UIElement)view.Content;
            view.Content = null;
            var grid = new Grid();
            grid.Children.Add(content);
            var handleArea = new Grid
            {
                Width = 28, Height = 28, Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right,
                Cursor = Cursors.SizeNWSE, ToolTip = "Tarik untuk mengubah ukuran"
            };
            var grip = new Path
            {
                Data = Geometry.Parse("M0,9 L9,0 M5,9 L9,5"),
                StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Opacity = 0
            };
            handleArea.Children.Add(grip);
            grid.Children.Add(handleArea);
            view.Content = grid;
            view.MouseEnter += (_, _) =>
            {
                grip.Stroke = view is ClockWindow
                    ? host.settings.ClockLayout == ClockLayout.Digital ? Brushes.Black : Brushes.White
                    : view.Foreground;
                WidgetFeedback.Fade(grip,.65,140);
            };
            view.MouseLeave += (_, _) => WidgetFeedback.Fade(grip,0,180);
        }

        // Share the battery gesture thresholds even when two presets have equal widths.
        private int CardPreset => view is ClockWindow
            ? host.settings.ClockLayout == ClockLayout.WorldRow ? 100 : 80
            : host.settings.WeatherLayout switch
            {
                WeatherLayout.Hourly => 100,
                WeatherLayout.Daily => 120,
                _ => 80
            };

        private bool BeginCardResize(MouseButtonEventArgs e)
        {
            var p = e.GetPosition(view);
            if (p.X < view.ActualWidth - 28 || p.Y < view.ActualHeight - 28) return false;
            if (!GetCursorPos(out start) || !GetWindowRect(handle, out resizeOrigin)
                || !WorkArea(MonitorFromWindow(handle,2), out resizeArea)) return false;
            Stop();
            initialPreset = CardPreset;
            resizeScale = Scale;
            movedDuringDrag = false;
            sizing = dragging = view.CaptureMouse();
            if (sizing) view.Cursor = Cursors.SizeNWSE;
            e.Handled = true;
            return true;
        }

        private void ResizeCard(Pixel cursor)
        {
            int dx = cursor.X - start.X, dy = cursor.Y - start.Y;
            double distance = (Math.Abs(dx) >= Math.Abs(dy) ? dx : dy) / resizeScale;
            int current = CardPreset;
            int next = PresetForDrag(initialPreset, current, distance);
            if (view is ClockWindow) next = Math.Min(100,next);
            if (current == next) return;

            if (view is ClockWindow)
                host.SetClockLayout(next == 80 ? host.settings.LastSmallClock : ClockLayout.WorldRow);
            else
                host.SetForecastLayout(next switch
                {
                    80 => host.settings.LastSmallWeather,
                    100 => WeatherLayout.Hourly,
                    _ => WeatherLayout.Daily
                });

            // Keep the original corner stable when reversing a drag at a monitor edge.
            int width = (int)Math.Round(view.Width * resizeScale);
            int height = (int)Math.Round(view.Height * resizeScale);
            Place(new Pixel(
                SnapAxis(resizeOrigin.Left,resizeArea.Left,resizeArea.Right-width,resizeScale,false),
                SnapAxis(resizeOrigin.Top,resizeArea.Top,resizeArea.Bottom-height,resizeScale,false)));
        }
    }
}