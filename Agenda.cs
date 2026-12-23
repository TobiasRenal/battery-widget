using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace BatteryWidget;

internal sealed record AgendaItem(Guid Id, string Title, DateOnly Date, TimeOnly? Time, bool Done);

internal sealed class Agenda
{
    private readonly string path;
    private List<AgendaItem> items = new();

    internal Agenda(string directory)
    {
        path = Path.Combine(directory, "agenda.json");
        try
        {
            if (!File.Exists(path)) return;
            items = JsonSerializer.Deserialize<List<AgendaItem>>(File.ReadAllText(path)) ?? throw new JsonException();
            if (items.Any(t => t == null || string.IsNullOrWhiteSpace(t.Title) || t.Id == Guid.Empty)
                || items.Select(t => t.Id).Distinct().Count() != items.Count) throw new JsonException();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            items.Clear();
            ReadFailed = true;
            WidgetLog.Error("agenda load", e);
        }
    }

    internal bool ReadFailed { get; }
    internal IEnumerable<AgendaItem> ForDay(DateOnly date) =>
        items.Where(t => t.Date == date).OrderBy(t => t.Time).ThenBy(t => t.Title);
    internal HashSet<DateOnly> Dates() => items.Select(t => t.Date).ToHashSet();

    internal void Save(AgendaItem item, bool remove = false)
    {
        if (ReadFailed) throw new IOException("Agenda tidak bisa dibaca.");
        var next = items.Where(t => t.Id != item.Id).ToList();
        if (!remove) next.Add(item);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(next));
        File.Move(path + ".tmp", path, true);
        items = next;
    }
}
