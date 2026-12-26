using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace BatteryWidget;

internal sealed record WeatherCity(string Name, double Latitude, double Longitude, string? Admin1, string? Country, string? Admin2 = null, string? Timezone = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Region => string.Join(", ", Array.FindAll(new[] { Admin2 == Name ? null : Admin2, Admin1, Country },
        part => !string.IsNullOrWhiteSpace(part)));
    public override string ToString() => string.Join(", ", Array.FindAll(new[] { Name, Admin1, Country },
        part => !string.IsNullOrWhiteSpace(part)));
}

internal static class Weather
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(12) };
    private record Places(WeatherCity[]? Results);

    internal static async Task<WeatherCity[]> Search(string query, CancellationToken token)
    {
        var url = "https://geocoding-api.open-meteo.com/v1/search?count=8&language=id&name=" + Uri.EscapeDataString(query);
        return (await Client.GetFromJsonAsync<Places>(url, token))?.Results ?? [];
    }

    internal static async Task<(int Code, string Range, Snapshot Data)> Read(WeatherCity city, CancellationToken token)
    {
        var snapshot = await Outlook(city,token);
        var data = snapshot.Daily;
        if (data?.Weather_code is not [int code, ..] || data.Temperature_2m_max is not [double high, ..]
            || data.Temperature_2m_min is not [double low, ..]) throw new InvalidDataException();
        return (code, $"{high:0}°/{low:0}°", snapshot);
    }

    internal record Snapshot(Current Current, Hours Hourly, Days Daily, int Utc_offset_seconds);
    internal record Current(DateTime Time, double? Temperature_2m, int? Weather_code, double? Wind_speed_10m, int Is_day);
    internal record Hours(DateTime[] Time, double?[] Temperature_2m, int?[] Weather_code, int[] Is_day, int?[] Precipitation_probability);
    internal record Days(DateTime[] Time, int?[] Weather_code, double?[] Temperature_2m_max, double?[] Temperature_2m_min,
        DateTime?[] Sunrise, DateTime?[] Sunset);

    internal static async Task<Snapshot> Outlook(WeatherCity city, CancellationToken token)
    {
        var url = FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={city.Latitude}&longitude={city.Longitude}&timezone=auto&forecast_days=6&current=temperature_2m,weather_code,wind_speed_10m,is_day&hourly=temperature_2m,weather_code,is_day,precipitation_probability&daily=weather_code,temperature_2m_max,temperature_2m_min,sunrise,sunset");
        var result = await Client.GetFromJsonAsync<Snapshot>(url, token);
        return Validate(result);
    }

    internal static Snapshot Validate(Snapshot? result)
    {
        if (result is not { Current.Temperature_2m: not null, Daily: { } days, Hourly: { } hours }
            || days.Time is not { Length: >= 6 } || days.Sunrise is not { Length: >= 6 } || days.Sunset is not { Length: >= 6 }
            || days.Temperature_2m_max is not { Length: >= 6 } || days.Temperature_2m_min is not { Length: >= 6 }
            || days.Weather_code is not { Length: >= 6 } || hours.Time is not { Length: >= 30 }
            || hours.Temperature_2m?.Length != hours.Time.Length || hours.Weather_code?.Length != hours.Time.Length
            || hours.Is_day?.Length != hours.Time.Length || hours.Precipitation_probability?.Length != hours.Time.Length)
            throw new InvalidDataException();
        return result;
    }

    internal static bool IsUnavailable(Exception e) => e is HttpRequestException or OperationCanceledException
        or JsonException or IOException or InvalidDataException;
}

public partial class CalendarWindow
{
    private readonly DispatcherTimer weatherTimer = new();
    private CancellationTokenSource? pendingWeather;
    private WeatherCity? lastCity;
    private DateTime expires;

    private void ChooseCity(object sender, RoutedEventArgs e) => host.ChooseCity(sender, e);

    private void StopWeather()
    {
        weatherTimer.Stop();
        pendingWeather?.Cancel();
        pendingWeather = null;
    }

    private void DrawWeather(int code)
    {
        Sun.Visibility = code is <= 2 or 80 or 81 ? Visibility.Visible : Visibility.Collapsed;
        Cloud.Visibility = code == 0 ? Visibility.Collapsed : Visibility.Visible;
        Rain.Visibility = code is >= 51 and <= 67 or >= 80 and <= 82 ? Visibility.Visible : Visibility.Collapsed;
        Symbol.Text = code switch
        {
            45 or 48 => "≡",
            71 or 73 or 75 or 77 or 85 or 86 => "❄",
            >= 95 => "ϟ",
            _ => ""
        };
    }

    internal async void RefreshWeather()
    {
        StopWeather();
        if (!IsVisible || DatePanel.Visibility != Visibility.Visible) return;
        var city = host.City;
        if (city == null)
        {
            lastCity = null;
            DrawWeather(2);
            SummaryText.Text = "Pilih kota";
            Summary.ToolTip = "Pilih kota untuk cuaca";
            return;
        }
        var now = DateTime.Now;
        if (city == lastCity && expires > now)
        {
            weatherTimer.Interval = expires - now;
            weatherTimer.Start();
            return;
        }
        Summary.ToolTip = $"{city} · Hari ini (°C) · Open-Meteo";
        SummaryText.Text = "…";
        DrawWeather(3);
        using var request = new CancellationTokenSource();
        pendingWeather = request;
        try
        {
            var result = await Weather.Read(city, request.Token);
            if (request.IsCancellationRequested) return;
            WeatherCache.Save(city,result.Data);
            DrawWeather(result.Code);
            SummaryText.Text = result.Range;
            expires = DateTime.Now.AddHours(1);
        }
        catch (Exception e) when (Weather.IsUnavailable(e))
        {
            if (request.IsCancellationRequested) return;
            SummaryText.Text = "Cuaca —";
            Summary.ToolTip = $"{city} · Cuaca belum tersedia. Dicoba lagi dalam 15 menit.";
            if (WeatherCache.Read(city) is { } cache &&
                cache.Daily.Time[0].Date == DateTime.UtcNow.AddSeconds(cache.Utc_offset_seconds).Date)
            {
                DrawWeather(cache.Daily.Weather_code[0] ?? 3);
                SummaryText.Text = $"{cache.Daily.Temperature_2m_max[0]:0}°/{cache.Daily.Temperature_2m_min[0]:0}°*";
                Summary.ToolTip = $"{city} · Offline · {cache.Current.Time:dd/MM HH:mm}";
            }
            expires = DateTime.Now.AddMinutes(15);
        }
        finally { if (pendingWeather == request) pendingWeather = null; }
        lastCity = city;
        weatherTimer.Interval = TimeSpan.FromSeconds(Math.Max(1, (expires - DateTime.Now).TotalSeconds));
        weatherTimer.Start();
    }
}
