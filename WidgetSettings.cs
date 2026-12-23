using System;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace BatteryWidget;

internal enum WeatherLayout { Hourly, Summary, Sun, Daily }

internal enum CalendarLayout { Wide, Date, Agenda, Full }

internal sealed record WidgetSettings
{
    public const double RowHeight = 200;
    public const double DoubleWidth = 2 * RowHeight + 12;

    public string? Monitor { get; init; }
    public double X { get; init; } = 12;
    public double Y { get; init; } = 12;
    public bool Right { get; init; } = true;
    public bool Bottom { get; init; }
    // Read legacy freeform dimensions once, then persist just the preset.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? BatteryWidth { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? BatteryHeight { get; init; }
    public int Size { get; init; } = 100;
    public bool Light { get; init; }
    public bool FollowWindowsTheme { get; init; }
    public bool Locked { get; init; }
    public bool BatteryVisible { get; init; } = true;
    public WeatherCity? City { get; init; }
    public CalendarLayout CalendarLayout { get; init; }
    public bool WeatherVisible { get; init; }
    public WeatherLayout WeatherLayout { get; init; }
    public double? WeatherX { get; init; }
    public double? WeatherY { get; init; }
    public bool WeatherLocked { get; init; }
    public bool CalendarVisible { get; init; }
    public bool CalendarLocked { get; init; }
    public bool CalendarRight { get; init; }
    public bool CalendarBottom { get; init; }
    public double? CalendarX { get; init; }
    public double? CalendarY { get; init; }
    public bool ClickThrough { get; init; }

    internal static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BatteryWidget", "settings.json");

    internal static WidgetSettings Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            var s = JsonSerializer.Deserialize<WidgetSettings>(File.ReadAllText(path)) ?? new();
            return s with
            {
                WeatherLayout = Enum.IsDefined(s.WeatherLayout) ? s.WeatherLayout : WeatherLayout.Hourly,
                CalendarLayout = Enum.IsDefined(s.CalendarLayout) ? s.CalendarLayout : CalendarLayout.Wide,
                BatteryWidth = null,
                BatteryHeight = null,
                Size = s.BatteryWidth is double width && s.BatteryHeight is > 0
                    ? (width >= 352 || width / s.BatteryHeight.Value >= 1.95 ? 120 : width < 288 ? 80 : 100)
                    : s.Size is 80 or 100 or 120 ? s.Size : 100,
                X = Math.Clamp(s.X, 0, 100000),
                Y = Math.Clamp(s.Y, 0, 100000)
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            WidgetLog.Error("read settings", e);
            return new();
        }
    }

    internal void Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, path, true);
    }
}

internal static class LoginStartup
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "BatteryWidget";
    private static string Command => $"\"{Environment.ProcessPath}\"";

    internal static bool Enabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Run);
        return string.Equals(key?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase);
    }

    internal static void Set(bool enabled)
    {
        if (enabled == Enabled()) return;
        using var key = Registry.CurrentUser.CreateSubKey(Run);
        if (enabled)
        {
            if (key.GetValue(Name) != null)
                throw new IOException("Nama startup sudah dipakai oleh instalasi lain.");
            key.SetValue(Name, Command, RegistryValueKind.String);
        }
        else key.DeleteValue(Name, false);
    }
}
