using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace BatteryWidget;

public partial class CalendarWindow : Window
{
    private static readonly CultureInfo Id = CultureInfo.GetCultureInfo("id-ID");
    private readonly MainWindow host;
    private readonly Agenda agenda = new(System.IO.Path.GetDirectoryName(WidgetSettings.FilePath)!);
    private readonly Frost glass = new();
    private readonly DispatcherTimer midnight = new();
    private DateOnly today = DateOnly.FromDateTime(DateTime.Today);
    private DateOnly selected;
    private bool light, blurred;
    internal IntPtr Backdrop => glass.Handle;

    internal CalendarWindow(MainWindow host, bool light)
    {
        this.host = host;
        selected = today;
        InitializeComponent();
        Motion = new MainWindow.WidgetMotion(host, this);
        InitHover();
        ApplyTheme(light);
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            MainWindow.MakePassive(handle);
            HwndSource.FromHwnd(handle)?.AddHook(Messages);
            try { blurred = glass.Attach(handle); }
            catch (Exception e) { WidgetLog.Error("calendar glass", e); glass.Dispose(); }
            if (blurred) glass.SetOpacity(0);
            Tint();
        };
        Loaded += (_, _) => { Motion.Fit(); PositionGlass(); CheckDate(); RefreshWeather(); };
        weatherTimer.Tick += (_, _) => RefreshWeather();
        LocationChanged += (_, _) => PositionGlass();
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(() => { Motion.Fit(); PositionGlass(); });
        midnight.Tick += (_, _) => CheckDate();
        Closed += (_, _) => { midnight.Stop(); StopWeather(); glass.Dispose(); };
    }

    private IntPtr Messages(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x21) { handled = true; return new IntPtr(3); }
        if (msg == 0x1E || (msg == 0x218 && (int)w is 7 or 18))
            Dispatcher.InvokeAsync(CheckDate);
        if (msg == 0x7E || (msg == 0x1A && (int)w == 47)) Dispatcher.InvokeAsync(Motion.Fit);
        return IntPtr.Zero;
    }

    private void CheckDate()
    {
        midnight.Stop();
        if (!IsVisible) return;
        var now = DateTime.Now;
        var date = DateOnly.FromDateTime(now);
        if (today != date)
        {
            if (selected == today) selected = date;
            today = date;
            RefreshWeather();
            RenderCalendar();
        }
        midnight.Interval = now.Date.AddDays(1).AddSeconds(1) - now;
        midnight.Start();
    }

    internal void PositionGlass()
    {
        if (!blurred || !IsVisible) return;
        try
        {
            glass.Resize(Width, Height, 24, VisualTreeHelper.GetDpi(this).DpiScaleX);
            glass.Position(true);
        }
        catch (Exception e)
        {
            WidgetLog.Error("calendar resize", e);
            blurred = false;
            glass.Dispose();
            Tint();
        }
    }

    private void OpenMenu(object sender, MouseButtonEventArgs e)
    {
        host.WidgetMenu(this);
        menuActive = host.ContextMenu.IsOpen;
        Highlight();
    }

    private void Tint() => Surface.Background = new SolidColorBrush(light
        ? Color.FromArgb(blurred ? (byte)205 : (byte)241, 245,247,252)
        : Color.FromArgb(blurred ? (byte)176 : (byte)234, 29,33,44));

    internal void ApplyTheme(bool value)
    {
        light = value;
        Resources["Ink"] = light ? Brushes.Black : Brushes.White;
        Resources["Red"] = new SolidColorBrush(light ? Color.FromRgb(200,34,45) : Color.FromRgb(255,105,100));
        Resources["Chip"] = new SolidColorBrush(light ? Color.FromArgb(22,0,0,0) : Color.FromArgb(36,255,255,255));
        Resources["Line"] = new SolidColorBrush(light ? Color.FromArgb(80,0,0,0) : Color.FromArgb(96,255,255,255));
        Tint();
        RenderCalendar();
    }

    private void Previous(object sender, RoutedEventArgs e) => Shift(-1);
    private void Next(object sender, RoutedEventArgs e) => Shift(1);
    private void Shift(int months)
    {
        if ((selected.Year == 1 && selected.Month == 1 && months < 0) ||
            (selected.Year == 9999 && selected.Month == 12 && months > 0)) return;
        SelectDate(selected.AddMonths(months));
    }
    private void GoToday(object sender, RoutedEventArgs e) => SelectDate(today);

    private void SelectDate(DateOnly date)
    {
        bool monthChanged = selected.Month != date.Month || selected.Year != date.Year;
        int direction = date.CompareTo(selected);
        if (selected != date) AgendaScroll.ScrollToTop();
        selected = date;
        RenderCalendar();
        if (monthChanged && Days.IsVisible) WidgetFeedback.Reveal(Days, direction * 5);
        if (Rows.IsVisible) WidgetFeedback.Reveal(Rows);
    }

    private void RenderCalendar()
    {
        Month.Text = selected.ToString("MMMM yyyy", Id);
        Weekday.Text = selected.ToString("dddd", Id).ToUpper(Id);
        Number.Text = selected.Day.ToString();
        Today.Visibility = selected == today ? Visibility.Collapsed : Visibility.Visible;
        MonthLabel.Text = selected.ToString("MMMM", Id).ToUpper(Id);
        MonthLabel.ToolTip = Month.Text;
        DayLabel.Text = selected.ToString("dddd", Id);
        BigNumber.Content = Number.Text;
        AgendaDay.Text = selected.ToString("ddd", Id).ToUpper(Id);
        AgendaDate.Text = selected.ToString("d MMM", Id).ToUpper(Id);
        BuildMonth();
        RenderAgenda();
    }

    private void RenderAgenda()
    {
        Rows.Children.Clear();
        Add.IsEnabled = !agenda.ReadFailed;
        if (DatePanel.Visibility == Visibility.Visible) return;
        int index = 0;
        foreach (var task in agenda.ForDay(selected))
        {
            bool banner = CompactAgenda && task.Time == null;
            var accent = banner || index++ % 2 == 0 ? Brushes.DodgerBlue : Brushes.MediumSeaGreen;
            var panel = new DockPanel { Height = banner ? 26 : 43, Margin = new Thickness(0,0,0,CompactAgenda ? 3 : 0), Opacity = task.Done ? .62 : 1 };
            var mark = new Button { Width = 17, Height = 17, Margin = new Thickness(0,0,6,0),
                BorderBrush = task.Done ? Brushes.DodgerBlue : (Brush)Resources["Line"],
                Background = task.Done ? Brushes.DodgerBlue : Brushes.Transparent,
                Foreground = Brushes.White, Content = task.Done ? "✓" : "", FontSize = 10,
                ToolTip = task.Done ? "Buka kembali" : "Tandai selesai" };
            if (CompactAgenda && !task.Done)
            {
                mark.Background = banner ? Brushes.Transparent : accent;
                mark.BorderBrush = banner ? Brushes.White : accent;
                mark.Width = mark.Height = 12;
                mark.Margin = new Thickness(4,0,4,0);
            }
            mark.Click += (_, _) => Commit(task with { Done = !task.Done });
            panel.Children.Add(mark);
            var label = new StackPanel();
            label.Children.Add(new TextBlock { Text = task.Title, FontSize = 13, FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis, TextDecorations = task.Done ? TextDecorations.Strikethrough : null });
            label.Children.Add(new TextBlock { Text = task.Time?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? "Sepanjang hari", FontSize = 12, Opacity = .72 });
            if (CompactAgenda)
            {
                var time = label.Children[1];
                label.Children.RemoveAt(1);
                if (!banner) label.Children.Insert(0, time);
            }
            var edit = new Button { Content = label, ToolTip = task.Title, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            if (banner) edit.Foreground = Brushes.White;
            edit.Click += (_, _) => Edit(task);
            panel.Children.Add(edit);
            if (banner) Rows.Children.Add(new Border { CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Color.FromRgb(222,75,24)), Child = panel, Margin = new Thickness(0,0,0,4) });
            else Rows.Children.Add(panel);
        }
        if (Rows.Children.Count > 0) return;
        Rows.Children.Add(new TextBlock { Text = agenda.ReadFailed ? "Agenda tidak bisa dibaca." : "Belum ada tugas",
            Opacity = .7, FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,6,0,4) });
        if (agenda.ReadFailed) return;
        var create = new Button { Content = "+  Tambah tugas", FontSize = 12, Foreground = (Brush)Resources["Red"],
            HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(0,3,3,3) };
        create.Click += AddTask;
        Rows.Children.Add(create);
    }

    private void AddTask(object sender, RoutedEventArgs e) => NewTask();
    internal void NewTask() => Edit(null);
    private void Edit(AgendaItem? task)
    {
        var editor = new TaskEditor(task, selected, light) { Owner = this };
        if (editor.ShowDialog() == true && editor.Result != null) Commit(editor.Result, editor.Remove);
    }

    private void Commit(AgendaItem item, bool remove = false)
    {
        try { agenda.Save(item, remove); SelectDate(item.Date); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            WidgetLog.Error("agenda save", e);
            MessageBox.Show("Perubahan tugas belum tersimpan. Periksa akses folder BatteryWidget.", "Glance");
        }
    }
}
