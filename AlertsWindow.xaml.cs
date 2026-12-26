using System;
using System.Globalization;
using System.Media;
using System.Windows;
using System.Windows.Threading;

namespace BatteryWidget;

public partial class AlertsWindow : Window
{
    private readonly MainWindow host;
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private int rings;

    internal AlertsWindow(MainWindow host, bool light)
    {
        this.host = host;
        InitializeComponent();
        MainWindow.StyleDialog(this,light);
        bool twelve = host.AlertSettings.Use12Hour;
        if (twelve) TimeHelp.Text = "Waktu Windows · h:mm AM/PM";
        TimeInput.Text = (host.AlertSettings.AlarmDue?.ToLocalTime() ?? DateTimeOffset.Now.AddMinutes(5))
            .ToString(twelve ? "h:mm tt" : "HH:mm",CultureInfo.InvariantCulture);
        tick.Tick += (_,_) => { Sync(); if (rings > 0 && --rings % 3 == 0) SystemSounds.Exclamation.Play(); };
        Closed += (_,_) => tick.Stop();
        Sync();
        tick.Start();
    }

    internal void Ring(string message)
    {
        Notice.Text = message;
        Banner.Visibility = Visibility.Visible;
        rings = 30;
        SystemSounds.Exclamation.Play();
        Topmost = true;
        Sync();
    }

    private void Silence(object sender,RoutedEventArgs e)
    {
        Topmost = false;
        rings = 0;
        Banner.Visibility = Visibility.Collapsed;
    }

    private void Sync()
    {
        var s = host.AlertSettings;
        CancelAlarm.IsEnabled = s.AlarmDue.HasValue;
        AlarmStatus.Text = s.AlarmDue is DateTimeOffset due
            ? due.ToLocalTime().ToString(s.Use12Hour ? "dd MMM · h:mm tt" : "dd MMM · HH:mm",CultureInfo.InvariantCulture)
            : "Belum ada alarm";
        var left = s.TimerDue - DateTimeOffset.UtcNow ?? s.PausedTimer;
        Clear.IsEnabled = left.HasValue;
        DurationInput.IsEnabled = !left.HasValue;
        Run.Content = s.TimerDue.HasValue ? "Jeda" : s.PausedTimer.HasValue ? "Lanjut" : "Mulai";
        Remaining.Text = left.HasValue ? TimeSpan.FromSeconds(Math.Max(0,Math.Ceiling(left.Value.TotalSeconds))).ToString(@"hh\:mm\:ss") : "";
    }

    private void SetAlarm(object sender,RoutedEventArgs e)
    {
        if (!TimeOnly.TryParseExact(TimeInput.Text.Trim(),["HH:mm","H:mm","h:mm tt","hh:mm tt"],CultureInfo.InvariantCulture,DateTimeStyles.None,out var time))
        { Error.Text = "Gunakan waktu seperti 07:30 atau 18:45."; return; }
        var next = DateTime.Today + time.ToTimeSpan();
        if (next <= DateTime.Now) next = next.AddDays(1);
        if (TimeZoneInfo.Local.IsInvalidTime(next)) { Error.Text = "Jam ini tidak tersedia saat perubahan zona waktu."; return; }
        host.ScheduleAlarm(new DateTimeOffset(next));
        Error.Text = "";
        Sync();
    }

    private void ClearAlarm(object sender,RoutedEventArgs e) { host.ScheduleAlarm(null); Sync(); }
    private void ResetTimer(object sender,RoutedEventArgs e) { host.ScheduleTimer(null,null); Sync(); }

    private void ToggleTimer(object sender,RoutedEventArgs e)
    {
        Error.Text = "";
        var s = host.AlertSettings;
        var now = DateTimeOffset.UtcNow;
        if (s.TimerDue is DateTimeOffset due)
        {
            if (due > now) host.ScheduleTimer(null,due-now);
        }
        else
        {
            if (!TimeSpan.TryParseExact(DurationInput.Text.Trim(),@"hh\:mm\:ss",CultureInfo.InvariantCulture,out var duration)
                || duration <= TimeSpan.Zero)
            {
                if (!s.PausedTimer.HasValue) { Error.Text = "Masukkan durasi 00:00:01 sampai 23:59:59."; return; }
            }
            host.ScheduleTimer(now+(s.PausedTimer ?? duration),null);
        }
        Sync();
    }
}

public partial class MainWindow
{
    private AlertsWindow? alerts;
    private readonly DispatcherTimer alertTimer = new();
    internal WidgetSettings AlertSettings => settings;

    internal void OpenAlerts(object sender,RoutedEventArgs e) => Dispatcher.InvokeAsync(() => ShowAlerts());

    private void ShowAlerts(string? message = null)
    {
        if (closed || desktopStopped) return;
        if (alerts == null)
        {
            alerts = new AlertsWindow(this,lightMode);
            alerts.Closed += (_,_) => alerts = null;
        }
        if (message != null) alerts.Ring(message);
        alerts.Show();
        alerts.Activate();
    }

    internal void ScheduleAlarm(DateTimeOffset? due)
    {
        settings = settings with { AlarmDue = due };
        SavePreferences();
        CheckAlerts();
    }

    internal void ScheduleTimer(DateTimeOffset? due,TimeSpan? paused)
    {
        settings = settings with { TimerDue = due, PausedTimer = paused };
        SavePreferences();
        CheckAlerts();
    }

    private void CheckAlerts()
    {
        alertTimer.Stop();
        if (closed || desktopStopped || suspended) return;
        var now = DateTimeOffset.UtcNow;
        bool alarm = settings.AlarmDue <= now;
        bool timerDone = settings.TimerDue <= now;
        if (alarm || timerDone)
        {
            settings = settings with { AlarmDue = alarm ? null : settings.AlarmDue, TimerDue = timerDone ? null : settings.TimerDue };
            SavePreferences();
            ShowAlerts(alarm && timerDone ? "Alarm dan timer selesai" : alarm ? "Waktunya alarm" : "Timer selesai");
        }
        var next = settings.AlarmDue;
        if (next == null || settings.TimerDue < next) next = settings.TimerDue;
        if (next is null) return;
        alertTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp((next.Value-now).TotalMilliseconds,20,60000));
        alertTimer.Start();
    }
}