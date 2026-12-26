using System;
using System.IO;
using System.Text.Json;

namespace BatteryWidget;

internal static class WeatherCache
{
    private record Entry(double Latitude, double Longitude, DateTimeOffset Saved, Weather.Snapshot Forecast);
    private static readonly string FileName = Path.Combine(Path.GetDirectoryName(WidgetSettings.FilePath)!, "weather.json");

    internal static Weather.Snapshot? Read(WeatherCity city)
    {
        try
        {
            if (!File.Exists(FileName) || new FileInfo(FileName).Length > 256000) return null;
            var entry = JsonSerializer.Deserialize<Entry>(File.ReadAllText(FileName));
            if (entry == null || entry.Latitude != city.Latitude || entry.Longitude != city.Longitude ||
                (DateTimeOffset.UtcNow - entry.Saved).TotalHours is < 0 or > 24) return null;
            return Weather.Validate(entry.Forecast);
        }
        catch (Exception e) when (Weather.IsUnavailable(e) || e is UnauthorizedAccessException) { return null; }
    }

    internal static void Save(WeatherCity city, Weather.Snapshot value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            var entry = new Entry(city.Latitude, city.Longitude, DateTimeOffset.UtcNow, value);
            File.WriteAllText(FileName + ".tmp",JsonSerializer.Serialize(entry));
            File.Move(FileName + ".tmp",FileName,true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { WidgetLog.Error("weather cache",e); }
    }

    internal static void Clear()
    {
        try { File.Delete(FileName); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { WidgetLog.Error("weather cache",e); }
    }
}