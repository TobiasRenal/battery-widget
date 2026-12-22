using System;
using System.Runtime.InteropServices;

namespace BatteryWidget;

internal sealed class BatteryEstimate
{
    [StructLayout(LayoutKind.Explicit, Size = 32)]
    internal struct Flow
    {
        [FieldOffset(8)] public uint Capacity;
        [FieldOffset(12)] public uint Remaining;
        [FieldOffset(16)] public int Rate;
    }

    [DllImport("powrprof.dll")]
    private static extern int CallNtPowerInformation(int level, IntPtr input, uint inputSize,
        out Flow output, uint outputSize);

    internal static Flow ReadFlow() =>
        CallNtPowerInformation(5, IntPtr.Zero, 0, out var flow, 32) == 0 ? flow : default;

    private int direction, startPercent;
    private long startTime, lastTime;

    internal string Describe(int? percent, bool charging, byte ac, int seconds, Flow flow, long now)
    {
        int sign = percent is null or 100 ? 0 : charging ? 1 : ac == 0 ? -1 : 0;
        int current = percent ?? 0;
        // Discard samples across sleep, charger changes and battery gauge corrections.
        if (direction != sign || now - lastTime > 90000 || (current - startPercent) * sign < 0)
        {
            startTime = now;
            startPercent = current;
            direction = sign;
        }
        lastTime = now;
        if (percent is null) return "Data tidak tersedia";
        if (current == 100) return "Baterai penuh";
        if (sign == 0) return ac == 1 ? "Tersambung · tidak mengisi" : "Status tidak tersedia";

        double minutes = 0;
        if (!charging && seconds > 0)
            minutes = seconds / 60d;
        else if (flow.Capacity is > 0 and < uint.MaxValue && flow.Remaining <= flow.Capacity
            && flow.Rate != int.MinValue && flow.Rate * sign > 0)
        {
            double energy = charging ? flow.Capacity - flow.Remaining : flow.Remaining;
            minutes = 60 * energy / Math.Abs(flow.Rate);
        }

        int change = Math.Abs(current - startPercent);
        if (minutes <= 0 && change >= 2 && now - startTime >= 60000)
            minutes = (now - startTime) / 60000d * (charging ? 100 - current : current) / change;

        if (!double.IsFinite(minutes) || minutes <= 0 || minutes > 10080) return charging ? "Mengisi daya" : "Pakai baterai";
        int total = (int)Math.Ceiling(minutes);
        string time = total < 60 ? $"{total} mnt" : $"{total / 60} j {total % 60:00} mnt";
        return charging ? $"Penuh ≈ {time}" : $"Sisa ≈ {time}";
    }
}

