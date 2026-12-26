using System;
using System.Windows;
using System.Windows.Controls;

namespace BatteryWidget;

public partial class MainWindow
{
    private ClockWindow? clockView;
    private static readonly WeatherCity[] DefaultCities =
    [
        new("São Paulo", -23.55, -46.63, null, "Brasil", Timezone:"America/Sao_Paulo"),
        new("Dakar", 14.72, -17.47, null, "Senegal", Timezone:"Africa/Dakar"),
        new("Mumbai", 19.08, 72.88, null, "India", Timezone:"Asia/Kolkata"),
        new("Shenzhen", 22.54, 114.06, null, "Tiongkok", Timezone:"Asia/Shanghai")
    ];

    internal void SetClock(bool show)
    {
        if (!show) { DismissCard(clockView); return; }
        if (clockView != null) { KeepCard(clockView); return; }
        var view = clockView = new ClockWindow(this);
        ApplyClock();
        var work = SystemParameters.WorkArea;
        view.Left = settings.ClockX ?? work.Left + 12;
        view.Top = settings.ClockY ?? work.Top + 12;
        view.Closed += (_, _) =>
        {
            clockView = null;
            if (desktopStopped) return;
            settings = settings with { ClockVisible = false };
            SavePreferences();
        };
        settings = settings with { ClockVisible = true };
        AttachEditor(view);
        view.Show();
        QueuePlacement();
        SavePreferences();
    }

    private void ApplyClock()
    {
        if (clockView == null) return;
        var cities = new WeatherCity?[4];
        for (int i=0;i<4;i++) cities[i] = settings.WorldCities[i] ?? DefaultCities[i];
        clockView.SetFormat(settings.Use12Hour,settings.ShowSecondsHand);
        clockView.Configure(settings.ClockLayout, settings.ClockLayout >= ClockLayout.WorldGrid ? cities : [settings.ClockCity]);
    }

    private void SaveClockPosition()
    {
        if (clockView is not { IsVisible: true } view || desktopStopped) return;
        settings = settings with { ClockX = view.Left, ClockY = view.Top };
        SavePreferences();
    }

    private void SetClockLayout(ClockLayout layout)
    {
        settings = settings with
        {
            ClockLayout = layout,
            LastSmallClock = layout == ClockLayout.WorldRow ? settings.LastSmallClock : layout
        };
        if (clockView == null) SetClock(true);
        else { ApplyClock(); SavePreferences(); }
    }

    private void ChooseClock(object sender, RoutedEventArgs e) =>
        SetClockLayout((ClockLayout)int.Parse((string)((MenuItem)sender).Tag));

    private void ToggleClockLock(object sender, RoutedEventArgs e)
    {
        settings = settings with { ClockLocked = ClockLock.IsChecked };
        SavePreferences();
    }

    private void HideClockClick(object sender, RoutedEventArgs e) => SetClock(false);

    private void PopulateClockCities()
    {
        ClockCities.Items.Clear();
        bool world = settings.ClockLayout >= ClockLayout.WorldGrid;
        for (int i=0;i<(world ? 4 : 1);i++)
        {
            int slot = world ? i : -1;
            var city = world ? settings.WorldCities[i] ?? DefaultCities[i] : settings.ClockCity;
            var item = new MenuItem { Header = world ? $"{i+1} · {city!.Name}…" : (city?.Name ?? "Waktu lokal") + "…" };
            item.Click += (_, _) => Dispatcher.InvokeAsync(() => PickClockCity(slot, city));
            ClockCities.Items.Add(item);
        }
    }

    private void PickClockCity(int slot, WeatherCity? city)
    {
        if (clockView == null) return;
        var picker = new CityPicker(city,lightMode) { Owner = clockView, Title = "Kota jam" };
        picker.RemoveCity.Content = slot < 0 ? "Waktu lokal" : "Kota awal";
        if (picker.ShowDialog() != true) return;
        if (picker.Selected is { } chosen && (chosen.Timezone == null || !TimeZoneInfo.TryFindSystemTimeZoneById(chosen.Timezone, out _)))
        {
            MessageBox.Show("Zona waktu kota ini tidak tersedia di Windows. Pilih kota lain.", "Glance");
            return;
        }
        if (slot < 0) settings = settings with { ClockCity = picker.Selected };
        else settings.WorldCities[slot] = picker.Selected;
        ApplyClock();
        SavePreferences();
    }
}