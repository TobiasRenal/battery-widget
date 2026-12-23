using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BatteryWidget;

public partial class TaskEditor : Window
{
    private static readonly CultureInfo Indonesian = CultureInfo.GetCultureInfo("id-ID");
    private DateOnly selected, month;
    internal AgendaItem? Result { get; private set; }
    internal bool Remove { get; private set; }

    internal TaskEditor(AgendaItem? item, DateOnly date, bool light)
    {
        InitializeComponent();
        MainWindow.StyleDialog(this, light);
        Result = item;
        Title = item == null ? "Tambah tugas" : "Edit tugas";
        Delete.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
        SelectDay(date);
        TaskName.TextChanged += (_, _) =>
        {
            Hint.Visibility = TaskName.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Error.Text = "";
        };
        TaskName.Text = item?.Title ?? "";
        Clock.Text = item?.Time?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? "09:00";
        AllDay.IsChecked = item != null && item.Time == null;
        Loaded += (_, _) => TaskName.Focus();
    }

    private void ChangeTime(object sender, RoutedEventArgs e)
    {
        Clock.IsEnabled = AllDay.IsChecked != true;
        TimeRow.Opacity = Clock.IsEnabled ? 1 : .45;
        TimeRow.IsEnabled = Clock.IsEnabled;
        Error.Text = "";
    }

    private void ShowDates(object sender, RoutedEventArgs e)
    {
        if (Picker.IsVisible) { Picker.Visibility = Visibility.Collapsed; return; }
        month = new DateOnly(selected.Year, selected.Month, 1);
        DrawDates();
        Picker.Visibility = Visibility.Visible;
    }

    private void SelectDay(DateOnly date)
    {
        selected = date;
        Day.Content = date.ToString("ddd, d MMM yyyy", Indonesian) + "  ⌄";
        Picker.Visibility = Visibility.Collapsed;
    }

    private void Previous(object sender, RoutedEventArgs e) => Shift(-1);
    private void Next(object sender, RoutedEventArgs e) => Shift(1);
    private void Today(object sender, RoutedEventArgs e) => SelectDay(DateOnly.FromDateTime(DateTime.Today));
    private void Shift(int delta)
    {
        if ((month == DateOnly.MinValue && delta < 0) || (month.Year == 9999 && month.Month == 12 && delta > 0)) return;
        month = month.AddMonths(delta);
        DrawDates();
    }

    private void DrawDates()
    {
        Month.Text = month.ToString("MMMM yyyy", Indonesian);
        Dates.Children.Clear();
        foreach (var day in "SSRKJSM")
            Dates.Children.Add(new TextBlock { Text = day.ToString(), FontSize = 12, Opacity = .65,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        int offset = ((int)month.DayOfWeek + 6) % 7;
        for (int n = 0; n < offset; n++) Dates.Children.Add(new Border());
        for (int n = 0; n < DateTime.DaysInMonth(month.Year, month.Month); n++)
        {
            var date = month.AddDays(n);
            var button = new Button { Content = date.Day.ToString(), Width = 34, Height = 29, Padding = new Thickness(0),
                Background = date == selected ? Brushes.RoyalBlue : Brushes.Transparent,
                Foreground = date == selected ? Brushes.White : (Brush)FindResource("Ink") };
            button.Click += (_, _) => SelectDay(date);
            Dates.Children.Add(button);
        }
    }

    private bool ReadTime(out TimeOnly time)
    {
        if (TimeOnly.TryParseExact(Clock.Text.Trim(), new[] { "H:mm", "HH:mm" },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out time)) return true;
        Error.Text = "Masukkan jam seperti 09:30 atau 17:00.";
        return false;
    }

    private void Earlier(object sender, RoutedEventArgs e) => Adjust(-15);
    private void Later(object sender, RoutedEventArgs e) => Adjust(15);
    private void Adjust(int minutes)
    {
        if (!ReadTime(out var time)) return;
        var next = time.AddMinutes(minutes, out int days);
        if (selected.DayNumber + days < 0 || selected.DayNumber + days > DateOnly.MaxValue.DayNumber) return;
        if (days != 0) SelectDay(selected.AddDays(days));
        Clock.Text = next.ToString("HH:mm", CultureInfo.InvariantCulture);
        Error.Text = "";
    }

    private void Save(object sender, RoutedEventArgs e)
    {
        var title = TaskName.Text.Trim();
        if (title.Length == 0) { Error.Text = "Isi nama tugas dulu."; return; }
        TimeOnly? time = null;
        if (AllDay.IsChecked != true)
        {
            if (!ReadTime(out var parsed)) return;
            time = parsed;
        }
        Result = new(Result?.Id ?? Guid.NewGuid(), title, selected, time, Result?.Done ?? false);
        DialogResult = true;
    }

    private void DeleteTask(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Hapus tugas ini?", "Glance", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        Remove = true;
        DialogResult = true;
    }
}
