using System;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace BatteryWidget;

internal sealed record WidgetSettings
{
    public string? Monitor { get; init; }
    public double X { get; init; } = 12;
    public double Y { get; init; } = 12;
    public bool Right { get; init; } = true;
    public bool Bottom { get; init; }
    public int Size { get; init; } = 100;
    public bool Light { get; init; }
    public bool FollowWindowsTheme { get; init; }
    public bool Locked { get; init; }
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
                Size = s.Size is 80 or 100 or 120 ? s.Size : 100,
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
