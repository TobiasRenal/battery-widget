using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace BatteryWidget;

internal record Peripheral(string Name, string Icon, int? Level)
{
    public string Key { get; init; } = Name;
    public string Value => Level is int n ? $"{n}%" : "—";
}

internal sealed class BluetoothMonitor
{
    internal const string IsConnected = "System.Devices.Aep.IsConnected";
    private const string Container = "System.Devices.ContainerId";
    private const string EndpointContainer = "System.Devices.Aep.ContainerId";
    private const string Categories = "System.Devices.CategoryIds";
    private const string Battery = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private const string Appearance = "System.Devices.Aep.Bluetooth.Le.Appearance";
    private readonly Dictionary<string, (long Time, List<Peripheral> Rows)> cache = new();

    private static object? Get(DeviceInformation device, string key)
    {
        try { return device.Properties.TryGetValue(key, out var value) ? value : null; }
        catch (KeyNotFoundException) { return null; }
    }

    private static async Task<DeviceInformationCollection> Connected(string selector, CancellationToken token) =>
        await DeviceInformation.FindAllAsync(selector, new[] { EndpointContainer, Appearance, IsConnected },
            DeviceInformationKind.AssociationEndpoint).AsTask(token);

    public async Task<List<Peripheral>> ReadAsync(CancellationToken token)
    {
        var le = await Connected(BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected), token);
        var classic = await Connected(BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected), token);
        var endpoints = le.Concat(classic).Where(d => Get(d, IsConnected) is not false).GroupBy(d =>
            Get(d, EndpointContainer) is Guid id && id != Guid.Empty ? id.ToString() : d.Id).ToList();
        foreach (var key in cache.Keys.Except(endpoints.Select(g => g.Key)).ToArray())
            cache.Remove(key);

        var result = new List<Peripheral>();
        if (endpoints.Count == 0) return result;
        // Query only the PnP nodes belonging to connected Bluetooth containers.
        var clauses = endpoints.Where(g => Guid.TryParse(g.Key, out _))
            .Select(g => $"{Container}:=\"{{{g.Key}}}\"");
        string filter = string.Join(" OR ", clauses);
        // An empty selector enumerates every PnP node, even though none can match.
        IEnumerable<DeviceInformation> devices = filter.Length == 0
            ? Array.Empty<DeviceInformation>()
            : await DeviceInformation.FindAllAsync(filter, new[] { Container, Categories, Battery },
                DeviceInformationKind.Device).AsTask(token);
        var nodes = devices.ToLookup(d => Get(d, Container)?.ToString());
        foreach (var group in endpoints)
        {
            var device = group.First();
            var name = group.Select(d => d.Name).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "Bluetooth";
            var parts = nodes[group.Key];
            var categories = string.Join(" ", parts.SelectMany(d => Get(d, Categories) as string[] ?? Array.Empty<string>()));
            var icon = Icon(name, categories, Get(device, Appearance) as ushort?);
            int? level = parts.Select(d => Get(d, Battery)).OfType<byte>().Where(n => n <= 100)
                .Select(n => (int?)n).FirstOrDefault();
            if (le.Contains(device) && (level == null || icon == "\uE7F6"))
            {
                if (!cache.TryGetValue(group.Key, out var entry) || Environment.TickCount64 - entry.Time >= 60000)
                {
                    using var deviceTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    deviceTimeout.CancelAfter(1300);
                    var rows = await ReadServices(device.Id, name, icon, deviceTimeout.Token);
                    token.ThrowIfCancellationRequested();
                    cache[group.Key] = entry = (Environment.TickCount64, rows);
                }
                if (entry.Rows.Count > 1 || (level == null && entry.Rows.Count == 1))
                {
                    result.AddRange(entry.Rows.Select((row, i) => row with { Key = $"{group.Key}:{i}" }));
                    continue;
                }
            }
            result.Add(new(name, icon, level) { Key = group.Key });
        }
        return result.OrderBy(r => r.Name).ToList();
    }

    internal static string Icon(string name, string categories, ushort? appearance)
    {
        var kind = (categories + " " + name).ToLowerInvariant();
        if (appearance == 962 || kind.Contains("mouse")) return "\uE962";
        if (appearance == 961 || kind.Contains("keyboard")) return "\uE765";
        if (new[] { "headphone", "headset", "ear", "buds", "airpods", "tws", "audio" }.Any(kind.Contains))
            return "\uE7F6";
        return "\uE702";
    }

    private static async Task<List<Peripheral>> ReadServices(string id, string name, string icon, CancellationToken token)
    {
        var readings = new List<(string Label, byte Value)>();
        try
        {
            using var device = await BluetoothLEDevice.FromIdAsync(id).AsTask(token);
            if (device?.ConnectionStatus != BluetoothConnectionStatus.Connected) return new();
            var services = await device.GetGattServicesForUuidAsync(GattServiceUuids.Battery).AsTask(token);
            if (services.Status != GattCommunicationStatus.Success) return new();
            try
            {
                foreach (var service in services.Services)
                {
                    var levels = await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel).AsTask(token);
                    if (levels.Status != GattCommunicationStatus.Success) continue;
                    foreach (var c in levels.Characteristics)
                    {
                        if (!c.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Read)) continue;
                        var read = await c.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(token);
                        if (read.Status != GattCommunicationStatus.Success || read.Value.Length != 1) continue;
                        using var reader = DataReader.FromBuffer(read.Value);
                        byte value = reader.ReadByte();
                        if (value <= 100) readings.Add((c.UserDescription ?? "", value));
                    }
                }
            }
            finally { foreach (var service in services.Services) service.Dispose(); }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or InvalidOperationException
            or System.Runtime.InteropServices.COMException or System.IO.IOException or ArgumentException or OperationCanceledException)
        {
            WidgetLog.Error("GATT", e);
            // A disappearing or protected service can still have a Windows battery property.
            return new();
        }
        return readings.Select((r, i) =>
        {
            string label = r.Label.Trim();
            if (readings.Count > 1 && (label.Length == 0 || readings.Count(x => x.Label == r.Label) > 1))
                label = $"Baterai {i + 1}";
            return new Peripheral(readings.Count > 1 ? $"{name} · {label}" : name, icon, r.Value);
        }).ToList();
    }
}


