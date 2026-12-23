using System;
using System.Windows.Media;

namespace BatteryWidget;

internal sealed partial class WeatherWindow
{
    private readonly record struct Sky(uint Top, uint Horizon, uint Bottom, bool Light = false);

    private static Sky SkyFor(Weather.Snapshot snapshot, DateTime local)
    {
        int? code = snapshot.Current.Weather_code;
        int index = Array.FindIndex(snapshot.Daily.Time, t => t.Date == local.Date);
        bool day = snapshot.Current.Is_day == 1;
        if (index >= 0 && snapshot.Daily.Sunrise[index] is DateTime rise &&
            snapshot.Daily.Sunset[index] is DateTime set && rise < set)
        {
            day = local >= rise && local < set;
            bool morning = local < rise + (set - rise) / 2;
            double minutes = (local - (morning ? rise : set)).TotalMinutes;
            if (!morning) minutes = -minutes;
            // Keep the weather visible even during the warm twilight hours.
            if (minutes is >= -35 and < 50)
                return code switch
                {
                    >= 95 => new(0x28283F, 0x56506A, 0x807483),
                    >= 51 => new(0x394B63, 0x69778B, 0x96898B),
                    >= 3 => new(0x485B78, 0x81889B, 0xB59992),
                    _ when morning => new(0x829FDC, 0xF4BCBA, 0xFFDEA9, true),
                    _ => new(0x685998, 0xB26178, 0xCE8053)
                };
        }

        if (!day)
            return code switch
            {
                >= 95 => new(0x100F22, 0x2E2948, 0x48415E),
                71 or 73 or 75 or 77 or 85 or 86 => new(0x283D5B, 0x435D7B, 0x657C95),
                >= 51 => new(0x101C2C, 0x26394D, 0x394F62),
                45 or 48 => new(0x344252, 0x536171, 0x677684),
                3 => new(0x1D2B43, 0x344660, 0x52657B),
                2 => new(0x162748, 0x314976, 0x4A648B),
                _ => new(0x09143B, 0x1A326C, 0x315389)
            };

        return code switch
        {
            >= 95 => new(0x35425B, 0x55637A, 0x798499),
            71 or 73 or 75 or 77 or 85 or 86 => new(0xA2BCD4, 0xD0DFED, 0xE9F1F7, true),
            65 or 67 or 82 => new(0x8397AA, 0xA8B8C5, 0xC7D1D8, true),
            >= 51 => new(0x9BAEBD, 0xBAC8D1, 0xD6DFE3, true),
            45 or 48 => new(0xB2BEC6, 0xD2D8DB, 0xDFE4E6, true),
            3 => new(0x91ADC7, 0xB3CADB, 0xCDDCE7, true),
            2 => new(0x75B8E9, 0xA6D5F3, 0xD5E8F3, true),
            _ => new(0x56B4F4, 0x83CEFF, 0xB8E9FF, true)
        };
    }

    private static Color SkyColor(uint rgb) =>
        Color.FromArgb(248, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private void ApplySky()
    {
        var sky = data == null ? new Sky(0x124C89,0x326BA4,0x478BCC)
            : SkyFor(data, DateTime.UtcNow.AddSeconds(data.Utc_offset_seconds));
        Foreground = sky.Light ? new SolidColorBrush(Color.FromRgb(12,36,58)) : Brushes.White;
        card.Background = new LinearGradientBrush(new GradientStopCollection
        {
            new(SkyColor(sky.Top),0), new(SkyColor(sky.Horizon),.68), new(SkyColor(sky.Bottom),1)
        },90);
    }
}