using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BatteryWidget;

public partial class SettingsWindow : Window
{
    private readonly MainWindow widget;
    private bool? lightTheme;

    internal SettingsWindow(MainWindow widget)
    {
        this.widget = widget;
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height;
        AddTransparency("Battery","Baterai");
        AddTransparency("Calendar","Kalender");
        AddTransparency("Weather","Cuaca");
        AddTransparency("Clock","Jam");
    }

    private bool syncingTransparency;

    private void AddTransparency(string key,string title)
    {
        var row = new DockPanel { Margin = new Thickness(0,6,0,6) };
        var label = new TextBlock { Text = title, Width = 102, VerticalAlignment = VerticalAlignment.Center };
        var percent = new TextBlock { Width = 50, TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center, Text = "0%" };
        DockPanel.SetDock(percent,Dock.Right);
        var slider = new Slider { Minimum = 0, Maximum = 70, TickFrequency = 5, IsSnapToTickEnabled = true,
            SmallChange = 5, LargeChange = 10, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(slider,"Transparansi " + title);
        slider.ValueChanged += (_,_) =>
        {
            percent.Text = $"{slider.Value:0}%";
            if (!syncingTransparency) widget.SetTransparency(key,(int)slider.Value,!slider.IsMouseCaptureWithin);
        };
        slider.LostMouseCapture += (_,_) =>
        {
            if (!syncingTransparency) widget.SetTransparency(key,(int)slider.Value,true);
        };
        row.Children.Add(label);
        row.Children.Add(percent);
        row.Children.Add(slider);
        TransparencyRows.Children.Add(row);
    }

    internal void SyncTransparency(WidgetSettings settings)
    {
        Twelve.IsChecked = settings.Use12Hour;
        Seconds.IsChecked = settings.ShowSecondsHand;
        syncingTransparency = true;
        int[] values = [settings.BatteryTransparency,settings.CalendarTransparency,
            settings.WeatherTransparency,settings.ClockTransparency];
        for (int i=0;i<values.Length;i++)
        {
            var row = (DockPanel)TransparencyRows.Children[i];
            ((Slider)row.Children[2]).Value = values[i];
        }
        syncingTransparency = false;
    }

    internal void SetWidgets(bool battery, bool calendar, bool canHide, CalendarLayout layout, bool weather, WeatherLayout forecast, bool clock, ClockLayout clockLayout)
    {
        CityButton.Content = widget.City?.Name ?? "Pilih kota…";
        ShowBattery.IsEnabled = canHide;
        ShowBattery.IsChecked = battery;
        ShowClock.IsChecked = clock;
        ((RadioButton)ClockStyles.Children[(int)clockLayout]).IsChecked = true;
        ShowWeather.IsChecked = weather;
        (forecast switch
        {
            WeatherLayout.Summary => WeatherSummary,
            WeatherLayout.Sun => WeatherSun,
            WeatherLayout.Daily => WeatherDay,
            _ => WeatherHour
        }).IsChecked = true;
        ShowCalendar.IsChecked = calendar;
        var selected = layout switch
        {
            CalendarLayout.Date => DateCalendar,
            CalendarLayout.Agenda => AgendaCalendar,
            CalendarLayout.Full => FullCalendar,
            _ => WideCalendar
        };
        selected.IsChecked = true;
    }

    private void OpenAlerts(object sender,RoutedEventArgs e) => widget.OpenAlerts(sender,e);

    private void CityClick(object sender, RoutedEventArgs e) => widget.ChooseCity(sender, e);

    internal void Sync() => widget.SyncSettings(this);

    private Peripheral[] devices = [];
    private bool charging;

    internal void SetValues(int size, bool light, bool followWindows, bool locked, bool login, bool loginEnabled,
        Peripheral[] readings, string detail, bool isCharging)
    {
        if (lightTheme != light)
        {
            lightTheme = light;
            Resources["Ink"] = light ? Brushes.Black : Brushes.White;
            Resources["Base"] = new SolidColorBrush(light ? Color.FromRgb(241,242,246) : Color.FromRgb(29,31,37));
            Resources["Card"] = light ? Brushes.White : new SolidColorBrush(Color.FromRgb(45,47,54));
            Resources["Chip"] = new SolidColorBrush(light ? Color.FromRgb(232,233,239) : Color.FromRgb(66,69,78));
        }
        Small.IsChecked = size == 80;
        Medium.IsChecked = size == 100;
        Large.IsChecked = size == 120;
        (light ? Light : Dark).IsChecked = true;
        FollowWindows.IsChecked = followWindows;
        Dark.IsEnabled = Light.IsEnabled = !followWindows;
        Dark.Opacity = Light.Opacity = followWindows ? .6 : 1;
        Lock.IsChecked = locked;
        Login.IsEnabled = loginEnabled;
        Login.IsChecked = login;
        LaptopDetail.Text = string.IsNullOrEmpty(detail) ? "" : $"Laptop · {detail}";
        if (charging == isCharging && devices.SequenceEqual(readings)) return;
        devices = readings;
        charging = isCharging;
        Batteries.ItemsSource = readings.Select((device, index) => new
        {
            device.Name, device.Icon, device.Value,
            Indicator = new SolidColorBrush(BatteryPalette.Level(device.Level, index == 0 && charging))
        }).ToArray();
    }

    private void SlideSwitch(object sender, RoutedEventArgs e)
    {
        var toggle = (CheckBox)sender;
        if (!toggle.IsLoaded || toggle.Template.FindName("Knob", toggle) is not FrameworkElement knob) return;
        if (knob.RenderTransform is not TranslateTransform { IsFrozen: false } slide)
            knob.RenderTransform = slide = new TranslateTransform();
        var target = toggle.IsChecked == true ? 17d : 0d;
        var from = slide.X;
        slide.X = target;
        slide.BeginAnimation(TranslateTransform.XProperty,
            e.RoutedEvent != LoadedEvent && SystemParameters.ClientAreaAnimation
            ? DeviceTile.Ease(from, target, 180) : null);
    }

    internal void SetStatus(string text, bool ready)
    {
        Status.Text = text;
        Refresh.IsEnabled = ready;
    }

    private void Choice(object sender, RoutedEventArgs e)
    {
        var option = (RadioButton)sender;
        widget.SetOption(option.GroupName, int.Parse((string)option.Tag));
    }

    private void Toggle(object sender, RoutedEventArgs e)
    {
        var option = (CheckBox)sender;
        widget.SetOption((string)option.Tag, option.IsChecked == true ? 1 : 0);
    }

    private void RefreshClick(object sender, RoutedEventArgs e) => widget.RefreshNow(true);
    private void Reset(object sender, RoutedEventArgs e) => widget.SetOption("reset", 0);
    private void Done(object sender, RoutedEventArgs e) => Close();
}
