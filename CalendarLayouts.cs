using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BatteryWidget;

public partial class CalendarWindow
{
    private CalendarLayout layout;
    private bool Wide => layout == CalendarLayout.Wide;
    private bool CompactAgenda => layout == CalendarLayout.Agenda;

    internal void SetLayout(CalendarLayout value)
    {
        layout = value;
        bool full = layout == CalendarLayout.Full;
        bool small = layout == CalendarLayout.Date;
        Motion.Stop();
        Width = full || Wide ? WidgetSettings.DoubleWidth : WidgetSettings.RowHeight;
        Height = WidgetSettings.RowHeight;
        Surface.Padding = full ? new Thickness(18,10,18,10) : new Thickness(16,14,16,14);
        LeftColumn.Width = full ? new GridLength(166) : Wide ? new GridLength(147) : new GridLength(1, GridUnitType.Star);
        ((Grid)Surface.Child).ColumnDefinitions[1].Width = Wide || full ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        DatePanel.Visibility = Wide || small ? Visibility.Visible : Visibility.Collapsed;
        Arrows.Visibility = Wide ? Visibility.Visible : Visibility.Collapsed;
        Arrows.Margin = new Thickness(0,0,10,0);
        ListPanel.Visibility = CompactAgenda || full ? Visibility.Visible : Visibility.Collapsed;
        ListPanel.Margin = full ? new Thickness(0,0,12,0) : default;
        MonthPanel.Visibility = Wide || full ? Visibility.Visible : Visibility.Collapsed;
        Nav.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
        NavRow.Height = new GridLength(full ? 22 : 0);
        NumberPanel.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
        NumberRow.Height = new GridLength(full ? 51 : 0);
        Weekday.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
        AgendaTitle.Visibility = CompactAgenda ? Visibility.Visible : Visibility.Collapsed;
        AgendaScroll.Margin = CompactAgenda ? new Thickness(0,8,0,0) : default;
        BigNumber.VerticalAlignment = small ? VerticalAlignment.Bottom : VerticalAlignment.Center;
        BigNumber.Margin = small ? new Thickness(-5,0,0,-10) : new Thickness(-5,20,0,0);
        BigNumber.FontSize = small ? 68 : 72;
        Summary.HorizontalAlignment = small ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        WeatherPanel.Orientation = small ? Orientation.Vertical : Orientation.Horizontal;
        WeatherIcon.Width = small ? 35 : 25;
        WeatherIcon.Height = small ? 31 : 23;
        WeatherPanel.Children.Remove(WeatherIcon);
        WeatherPanel.Children.Insert(small ? 1 : 0, WeatherIcon);
        SummaryText.FontSize = small ? 12 : 13;
        RenderCalendar();
        if (IsVisible)
        {
            UpdateLayout();
            Motion.Fit();
            PositionGlass();
            if (SystemParameters.ClientAreaAnimation)
                Surface.Child.BeginAnimation(OpacityProperty, DeviceTile.Ease(.65,1,180));
            RefreshWeather();
        }
    }

    private void BuildMonth()
    {
        var first = new DateOnly(selected.Year, selected.Month, 1);
        int offset = Wide ? (int)first.DayOfWeek : ((int)first.DayOfWeek + 6) % 7;
        int length = DateTime.DaysInMonth(selected.Year, selected.Month);
        Headings.Children.Clear();
        Days.Children.Clear();
        if (MonthPanel.Visibility != Visibility.Visible) return;
        foreach (var label in Wide ? "MSSRKJS" : "SSRKJSM")
            Headings.Children.Add(new TextBlock { Text = label.ToString(), FontSize = 11, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = .56 });
        Days.Rows = Wide && offset + length <= 35 ? 5 : 6;
        var dates = agenda.Dates();
        for (int i = 0; i < Days.Rows * 7; i++)
        {
            int day = i - offset + 1;
            if (day < 1 || day > length)
            {
                int n = first.DayNumber + day - 1;
                Days.Children.Add(new TextBlock { Text = Wide && n >= 0 && n <= DateOnly.MaxValue.DayNumber
                    ? DateOnly.FromDayNumber(n).Day.ToString() : "", Opacity = .26,
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center });
                continue;
            }
            var date = first.AddDays(day - 1);
            bool marked = dates.Contains(date);
            var button = new Button { FontSize = 12, FontWeight = FontWeights.SemiBold,
                ToolTip = date.ToString("D", Id), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var background = Brushes.Transparent;
            if (date == today)
            {
                background = Wide ? Brushes.DodgerBlue : new SolidColorBrush(Color.FromRgb(234,54,61));
                button.Foreground = Brushes.White;
            }
            else if (marked && Wide)
            {
                background = new SolidColorBrush(light ? Color.FromRgb(255,229,181) : Color.FromArgb(95,255,163,42));
                button.Foreground = light ? Brushes.SaddleBrown : Brushes.Moccasin;
            }
            else if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) button.Opacity = .72;
            var border = new Border { CornerRadius = new CornerRadius(Wide ? 4 : 14), Background = background,
                Height = Wide ? (Days.Rows == 5 ? 25 : 21) : 21, Width = Wide ? 27 : 21,
                Child = new TextBlock { Text = day.ToString(), HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center } };
            if (date == selected && date != today)
            {
                border.BorderBrush = (Brush)Resources["Red"];
                border.BorderThickness = new Thickness(1);
            }
            button.Content = border;
            button.Click += (_, _) => SelectDate(date);
            var cell = new Grid();
            cell.Children.Add(button);
            if (marked && (!Wide || date == today)) cell.Children.Add(new System.Windows.Shapes.Ellipse
                { Width = 3, Height = 3, Fill = (Brush)Resources["Red"], VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false });
            Days.Children.Add(cell);
        }
    }
}
