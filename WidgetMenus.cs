using System.Windows;
using System.Windows.Controls;

namespace BatteryWidget;

public partial class MainWindow
{
    private enum MenuOrigin { Battery, Calendar, Weather, Clock, Tray }

    private void BatteryMenuOpening(object sender, ContextMenuEventArgs e) =>
        ConfigureMenu(MenuOrigin.Battery);

    // Choose rows before WPF measures the popup, including when opening near a screen edge.
    private void ConfigureMenu(MenuOrigin origin)
    {
        static void Show(bool visible, params UIElement[] rows)
        {
            foreach (var row in rows)
                row.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        Show(origin == MenuOrigin.Battery, RefreshItem, SizeMenu, LockItem, HideItem);
        Show(origin == MenuOrigin.Clock, ClockMenu, ClockCities, ClockLock, HideClock);
        Show(origin is MenuOrigin.Clock or MenuOrigin.Tray, AlertsItem);
        if (origin == MenuOrigin.Clock) PopulateClockCities();
        Show(origin == MenuOrigin.Calendar, TaskItem, LayoutMenu, CalendarLock, HideCalendar);
        Show(origin == MenuOrigin.Weather, CityItem, WeatherMenu, WeatherLock, HideWeather);
        Show(origin == MenuOrigin.Weather && City != null, ForecastItem);
        CityItem.Header = City == null ? "Pilih kota…" : "Ganti kota…";
        Show(origin != MenuOrigin.Tray, WidgetDivider);
        Show(origin == MenuOrigin.Tray, TrayDivider, ExitItem);
    }

    private void NewCalendarTask(object sender, RoutedEventArgs e) =>
        Dispatcher.InvokeAsync(() => calendar?.NewTask());

    private void HideCalendarClick(object sender, RoutedEventArgs e) => SetCalendar(false);
    private void HideWeatherClick(object sender, RoutedEventArgs e) => SetWeather(false);
}