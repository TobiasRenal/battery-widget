using System;
using System.Windows;
using System.Windows.Interop;

namespace BatteryWidget;

public partial class MainWindow
{
    private CalendarWindow? calendar;

    private void ChooseWidget(object sender, RoutedEventArgs e)
    {
        if (sender == BatteryChoice) SetBattery(BatteryChoice.IsChecked);
        else if (sender == ClockChoice) SetClock(ClockChoice.IsChecked);
        else if (sender == WeatherChoice) SetWeather(WeatherChoice.IsChecked);
        else SetCalendar(CalendarChoice.IsChecked);
    }

    private void RestoreWidgets()
    {
        if (closed) return;
        SetCalendar(settings.CalendarVisible);
        SetWeather(settings.WeatherVisible);
        SetClock(settings.ClockVisible);
        SetBattery(settings.BatteryVisible || !HideItem.IsEnabled);
    }

    private void SetBattery(bool visible)
    {
        if (visible != (IsVisible && !hiding)) ToggleWidget();
    }

    internal void SetCalendar(bool visible)
    {
        if (!visible) { DismissCard(calendar); return; }
        if (calendar != null) { KeepCard(calendar); return; }

        var view = new CalendarWindow(this, lightMode);
        calendar = view;
        view.SetLayout(settings.CalendarLayout);
        var area = SystemParameters.WorkArea;
        view.Left = settings.CalendarX ?? (Left < area.Left + area.Width / 2
            ? area.Right - view.Width - 20 : area.Left + 20);
        view.Top = settings.CalendarY ?? area.Top + 24;
        view.Closed += (_, _) =>
        {
            CancelSeparation();
            calendar = null;
            if (desktopStopped) return;
            settings = settings with { CalendarVisible = false };
            SavePreferences();
        };
        AttachEditor(view);
        view.Show();
        QueueCardFit();
        QueuePlacement();
        if (!settings.CalendarVisible)
        {
            settings = settings with { CalendarVisible = true };
            SavePreferences();
        }
        settingsWindow?.Sync();
    }

    private void ChooseLayout(object sender, RoutedEventArgs e) =>
        SetCalendarLayout((CalendarLayout)int.Parse((string)((FrameworkElement)sender).Tag));

    internal void SetCalendarLayout(CalendarLayout layout)
    {
        settings = settings with { CalendarLayout = layout };
        if (calendar == null) SavePreferences();
        else
        {
            calendar.SetLayout(layout);
            SaveCalendarPosition(calendar);
        }
    }

    internal WeatherCity? City => settings.City;

    internal void ChooseCity(object sender, RoutedEventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (closed) return;
            var picker = new CityPicker(settings.City, lightMode);
            if (settingsWindow?.IsVisible == true) picker.Owner = settingsWindow;
            else if (weatherView != null) picker.Owner = weatherView;
            else if (calendar != null) picker.Owner = calendar;
            else if (IsVisible) picker.Owner = this;
            if (picker.ShowDialog() != true) return;
            if (settings.City != picker.Selected) WeatherCache.Clear();
            settings = settings with { City = picker.Selected };
            SavePreferences();
            calendar?.RefreshWeather();
            weatherView?.Refresh();
        });
    }

    private void ToggleCalendarLock(object sender, RoutedEventArgs e)
    {
        settings = settings with { CalendarLocked = CalendarLock.IsChecked };
        SavePreferences();
    }

    internal void SaveCalendarPosition(CalendarWindow view)
    {
        if (dragOrigin.HasValue) return;
        settings = settings with { CalendarX = view.Left, CalendarY = view.Top,
            CalendarRight = view.Motion.Right, CalendarBottom = view.Motion.Bottom };
        SavePreferences();
    }

    internal void WidgetMenu(Window view)
    {
        if (trayOwner != null) ShowTrayMenu(trayOwner.Handle, view is ClockWindow ? MenuOrigin.Clock : view is CalendarWindow ? MenuOrigin.Calendar : MenuOrigin.Weather);
    }

    private IntPtr PlaceCalendar()
    {
        if (calendar is not { IsVisible: true } view || desktop == IntPtr.Zero) return desktop;
        var handle = new WindowInteropHelper(view).Handle;
        var after = GetWindow(desktop, 3);
        while (after != IntPtr.Zero && (after == view.Backdrop || !IsWindowVisible(after)))
            after = GetWindow(after, 3);
        if (after != handle) InsertBelow(handle, after);
        if (GetWindow(handle, 2) != view.Backdrop) view.PositionGlass();
        return handle;
    }
}
