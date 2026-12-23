using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BatteryWidget;

public partial class CityPicker : Window
{
    private CancellationTokenSource? pending;
    internal WeatherCity? Selected { get; private set; }

    internal CityPicker(WeatherCity? city, bool light)
    {
        InitializeComponent();
        MainWindow.StyleDialog(this, light);
        Current.Visibility = RemoveCity.Visibility = city == null ? Visibility.Collapsed : Visibility.Visible;
        Current.Text = $"Saat ini · {city}";
        foreach (string name in new[] { "Jakarta", "Bandung", "Surabaya", "Yogyakarta", "Denpasar" })
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock { Text = "\uE707", Style = (Style)FindResource("Glyph") });
            line.Children.Add(new TextBlock { Text = name, FontSize = 14 });
            var button = new Button { Content = line, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10,9,10,9), Background = Brushes.Transparent };
            button.Click += (_, _) => { Query.Text = name; Query.Focus(); Query.SelectAll(); };
            Suggestions.Children.Add(button);
        }
        Status.Text = "Saran kota";
        Query.TextChanged += (_, _) => Search();
        Loaded += (_, _) => Query.Focus();
        Closed += (_, _) => pending?.Cancel();
    }

    private void ShowMessage(string message)
    {
        Message.Text = message;
        Message.Visibility = Visibility.Visible;
        Cities.Visibility = Visibility.Collapsed;
    }

    private async void Search()
    {
        pending?.Cancel();
        string query = Query.Text.Trim();
        Cities.ItemsSource = null;
        Confirm.IsEnabled = false;
        Erase.Visibility = Query.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Hint.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = query.Length == 0 ? "Saran kota" : "Hasil pencarian";
        Suggestions.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Message.Visibility = Cities.Visibility = Visibility.Collapsed;
        if (query.Length == 0) return;
        if (query.Length < 2) { ShowMessage("Ketik satu huruf lagi."); return; }

        ShowMessage("Mencari kota…");
        using var request = new CancellationTokenSource();
        pending = request;
        try
        {
            await Task.Delay(300, request.Token);
            var results = await Weather.Search(query, request.Token);
            if (request.IsCancellationRequested) return;
            if (results.Length == 0) { ShowMessage("Kota tidak ditemukan. Coba ejaan lain."); return; }
            Message.Visibility = Visibility.Collapsed;
            Cities.Visibility = Visibility.Visible;
            Cities.ItemsSource = results;
            Cities.SelectedIndex = 0;
            Cities.ScrollIntoView(results[0]);
        }
        catch (Exception error) when (Weather.IsUnavailable(error))
        {
            if (!request.IsCancellationRequested) ShowMessage("Gagal mencari kota. Periksa koneksi lalu tekan Enter untuk mencoba lagi.");
        }
        finally { if (pending == request) pending = null; }
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Confirm.IsEnabled = Cities.SelectedItem is WeatherCity;

    private void NavigateResults(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Cities.SelectedItem == null)
        {
            if (pending == null && Query.Text.Trim().Length >= 2) Search();
            e.Handled = true;
        }
        if (Cities.Items.Count == 0 || e.Key is not (Key.Up or Key.Down)) return;
        Cities.SelectedIndex = Math.Clamp(Cities.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, Cities.Items.Count - 1);
        Cities.ScrollIntoView(Cities.SelectedItem);
        e.Handled = true;
    }

    private void ClearSearch(object sender, RoutedEventArgs e) { Query.Clear(); Query.Focus(); }
    private void Choose(object sender, RoutedEventArgs e)
    {
        if (Cities.SelectedItem is not WeatherCity city) return;
        Selected = city;
        DialogResult = true;
    }
    private void Clear(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Credit(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { Status.Text = e.Uri.AbsoluteUri; }
    }
}
