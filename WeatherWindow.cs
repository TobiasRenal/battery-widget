using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace BatteryWidget;

internal sealed partial class WeatherWindow : Window
{
    private readonly MainWindow host;
    internal MainWindow.WidgetMotion Motion { get; }
    private readonly Canvas face = new();
    private readonly Border card = new()
    {
        CornerRadius = new CornerRadius(24), BorderThickness = new Thickness(1),
        BorderBrush = new SolidColorBrush(Color.FromArgb(95,255,255,255))
    };
    private readonly DispatcherTimer timer = new();
    private CancellationTokenSource? pending;
    private Weather.Snapshot? data;
    private WeatherCity? city;
    private WeatherLayout layout;
    private string message = "Memuat cuaca…";
    private bool stale;

    internal WeatherWindow(MainWindow owner)
    {
        host = owner;
        Title = "Glance · Cuaca";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        ShowInTaskbar = ShowActivated = false;
        Background = Brushes.Transparent;
        FontFamily = (FontFamily)FindResource("WidgetText");
        Foreground = Brushes.White;
        Content = card;
        var layers = new Grid();
        layers.Children.Add(atmosphere);
        layers.Children.Add(face);
        card.Child = layers;
        WidgetFeedback.Attach(this, face);
        Motion = new MainWindow.WidgetMotion(host, this);
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            MainWindow.MakePassive(hwnd);
            HwndSource.FromHwnd(hwnd)?.AddHook(Messages);
        };
        Loaded += (_, _) => { Motion.Fit(); Refresh(); };
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(Motion.Fit);
        MouseRightButtonUp += (_, _) => host.WidgetMenu(this);
        MouseEnter += (_, _) => WidgetFeedback.Fade(card,1,140);
        MouseLeave += (_, _) => WidgetFeedback.Fade(card,.94,190);
        timer.Tick += (_, _) => Refresh();
        Closed += (_, _) => { timer.Stop(); pending?.Cancel(); StopSky(); };
    }

    private IntPtr Messages(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x21) { handled = true; return new IntPtr(3); }
        if (msg == 0x7E || (msg == 0x1A && (int)w == 47)) Dispatcher.InvokeAsync(Motion.Fit);
        if (msg == 0x218 && (int)w is 7 or 18) Dispatcher.InvokeAsync(Refresh);
        return IntPtr.Zero;
    }

    internal void SetLayout(WeatherLayout value)
    {
        Motion.Stop();
        bool changed = layout != value;
        layout = value;
        Width = value is WeatherLayout.Summary or WeatherLayout.Sun ? WidgetSettings.RowHeight : WidgetSettings.DoubleWidth;
        Height = value == WeatherLayout.Daily ? WidgetSettings.DoubleWidth : WidgetSettings.RowHeight;
        if (!IsVisible) return;
        UpdateLayout();
        Motion.Fit();
        Draw();
        if (changed) WidgetFeedback.Reveal(face);
    }

    internal async void Refresh()
    {
        timer.Stop();
        pending?.Cancel();
        if (!IsVisible) return;
        if (host.City != city)
        {
            city = host.City;
            data = city == null ? null : WeatherCache.Read(city);
            stale = data != null;
        }
        message = city == null ? "Pilih kota" : "Memuat cuaca…";
        Draw();
        if (city == null) return;
        using var request = new CancellationTokenSource();
        pending = request;
        try
        {
            var result = await Weather.Outlook(city, request.Token);
            if (request.IsCancellationRequested) return;
            data = result;
            WeatherCache.Save(city,result);
            stale = false;
        }
        catch (Exception e) when (Weather.IsUnavailable(e))
        {
            if (request.IsCancellationRequested) return;
            data = WeatherCache.Read(city);
            stale = true;
            message = "Coba lagi";
        }
        finally { if (pending == request) pending = null; }
        Draw();
        timer.Interval = TimeSpan.FromMinutes(stale ? 10 : 15);
        timer.Start();
    }

    private void Draw()
    {
        face.Children.Clear();
        ApplySky();
        AnimateSky();
        card.ToolTip = $"{city} · Open-Meteo · °C" + (data == null ? "" : $" · {data.Current.Time:dd/MM HH:mm}");
        if (data == null)
        {
            DrawIcon(Width/2-16,Height/2-54,2,false);
            if (city == null || stale)
            {
                var action = new Button { Content = message, Foreground = Brushes.White, FontSize = 16,
                    Background = Brushes.Transparent, BorderThickness = new Thickness(0), Width = 140, Height = 34 };
                action.Click += (s,e) => { if (city == null) host.ChooseCity(s,e); else Refresh(); };
                Put(action, Width/2-71, Height/2-11);
            }
            else Label(message,0,Height/2-6,16,Width-2,TextAlignment.Center);
            Label(stale ? "Cuaca belum tersedia" : city?.Name ?? "Cuaca",8,Height/2+24,13,Width-18,TextAlignment.Center,.8);
            return;
        }
        if (layout == WeatherLayout.Sun) SunCard(data);
        else Forecast(data);
        if (stale) Label($"Cache · {data.Current.Time:dd/MM HH:mm}",8,Height-20,11,Width-18,TextAlignment.Center);
    }

    private void Put(UIElement element, double x, double y)
    {
        Canvas.SetLeft(element,x);
        Canvas.SetTop(element,y);
        face.Children.Add(element);
    }

    private void Label(string value, double x, double y, double size, double width,
        TextAlignment align = TextAlignment.Left, double alpha = 1)
    {
        Put(new TextBlock { Text = value, FontSize = size, Width = width, TextAlignment = align,
            TextTrimming = TextTrimming.CharacterEllipsis, Opacity = alpha, Foreground = this.Foreground,
            FontFamily = size >= 20 ? (FontFamily)FindResource("WidgetDisplay") : FontFamily,
            FontWeight = size > 40 ? FontWeights.Light : FontWeights.SemiBold }, x,y);
    }

    private static string Temp(double? value) => value is double n ? $"{n:0}°" : "—";

    private static string Condition(int? code) => code switch
    {
        0 => "Cerah", 1 or 2 => "Cerah berawan", 3 => "Berawan", 45 or 48 => "Berkabut",
        >= 51 and <= 57 => "Gerimis", >= 71 and <= 77 or 85 or 86 => "Salju",
        >= 95 => "Badai petir", null => "—", _ => "Hujan"
    };

    private void Forecast(Weather.Snapshot snapshot)
    {
        var c = snapshot.Current;
        var days = snapshot.Daily;
        var hours = snapshot.Hourly;
        bool small = layout == WeatherLayout.Summary;
        Label(city!.Name,19,12,18,small ? 129 : 310);
        Label(Temp(c.Temperature_2m),17,31,small ? 44 : 54,small ? 112 : 178);
        DrawIcon(Width-50,14,c.Weather_code,c.Is_day == 0);
        string high = Temp(days.Temperature_2m_max[0]), low = Temp(days.Temperature_2m_min[0]);
        int first = Array.FindIndex(hours.Time, t => t > c.Time);
        if (small)
        {
            Label("↑"+high,117,42,16,61,TextAlignment.Right);
            Label("↓"+low,117,64,16,61,TextAlignment.Right,.72);
            var chance = hours.Precipitation_probability.Skip(Math.Max(first-1,0)).Take(6).Max();
            Label("Peluang hujan",19,91,15,162);
            Label(chance.HasValue ? $"{chance}% · 6 jam" : "—",19,111,15,164,alpha:.78);
            Label("Angin",19,136,15,162);
            Label(c.Wind_speed_10m is double wind ? $"{wind:0} km/jam" : "—",19,155,15,162,alpha:.78);
            return;
        }
        Label(Condition(c.Weather_code),185,46,17,205,TextAlignment.Right);
        Label($"↑{high}  ↓{low}",185,69,16,205,TextAlignment.Right,.9);
        if (layout == WeatherLayout.Daily) LineAt(98);
        for (int i=0; first>=0 && i<6 && first+i<hours.Time.Length; i++)
        {
            int j = first+i;
            double x = 14 + i*64;
            Label(hours.Time[j].ToString("HH:mm"),x,105,14,61,TextAlignment.Center,.78);
            DrawIcon(x+15,130,hours.Weather_code[j],hours.Is_day[j]==0);
            Label(Temp(hours.Temperature_2m[j]),x,159,16,61,TextAlignment.Center);
        }
        if (layout != WeatherLayout.Daily) return;
        LineAt(191);
        double min = days.Temperature_2m_min.Take(5).Min() ?? 0;
        double max = days.Temperature_2m_max.Take(5).Max() ?? 0;
        for (int i=0;i<5;i++)
        {
            double y = 207+i*39;
            Label(days.Time[i].ToString("ddd", CultureInfo.GetCultureInfo("id-ID")),20,y,16,55);
            DrawIcon(80,y-3,days.Weather_code[i],false);
            var lo = days.Temperature_2m_min[i];
            var hi = days.Temperature_2m_max[i];
            Label(Temp(lo),110,y,16,53,TextAlignment.Right,.7);
            Label(Temp(hi),340,y,16,50,TextAlignment.Right);
            Bar(174,y+10,165,new SolidColorBrush(Color.FromArgb(50,0,0,0)));
            if (lo is double a && hi is double b)
            {
                double scale = 160 / Math.Max(1,max-min);
                Bar(174+(a-min)*scale,y+10,5+(b-a)*scale,new LinearGradientBrush(Colors.PaleGreen,Colors.Gold,0));
            }
        }
    }

    private void LineAt(double y) => Put(new Rectangle { Width=370,Height=1,Fill=Foreground,Opacity=.35 },20,y);
    private void Bar(double x,double y,double width,Brush fill) =>
        Put(new Rectangle { Width=width,Height=5,RadiusX=3,RadiusY=3,Fill=fill },x,y);
}