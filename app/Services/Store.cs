using System.Collections.ObjectModel;
using System.Text.Json;
using TodoLists.Models;

namespace TodoLists.Services;

/// <summary>Root object of data.json.</summary>
public class AppData
{
    public List<Category> Categories { get; set; } = new();
    public List<Beer> Beers { get; set; } = new();
    public List<EventItem> Events { get; set; } = new();
    public List<KaraokeItem> Karaoke { get; set; } = new();
}

public static class Store
{
    static readonly string FilePath = Path.Combine(FileSystem.AppDataDirectory, "data.json");
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static ObservableCollection<Category> Categories { get; private set; } = new();
    public static ObservableCollection<Beer> Beers { get; private set; } = new();
    public static ObservableCollection<EventItem> Events { get; private set; } = new();
    public static ObservableCollection<KaraokeItem> Karaoke { get; private set; } = new();

    static bool _loaded;

    /// <summary>Loads data.json unless that has happened already. The home screen widget can start the app's
    /// process without its UI, so it calls this before touching the data.</summary>
    public static void EnsureLoaded()
    {
        if (!_loaded) Load();
    }

    public static void Load()
    {
        _loaded = true;
        try
        {
            if (!File.Exists(FilePath)) return;
            var json = File.ReadAllText(FilePath);

            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                // legacy format: the file was just a list of categories
                var list = JsonSerializer.Deserialize<List<Category>>(json);
                if (list != null) Categories = new ObservableCollection<Category>(list);
            }
            else
            {
                var data = JsonSerializer.Deserialize<AppData>(json);
                if (data != null)
                {
                    Categories = new ObservableCollection<Category>(data.Categories ?? new());
                    Beers = new ObservableCollection<Beer>(data.Beers ?? new());
                    Events = new ObservableCollection<EventItem>(data.Events ?? new());
                    Karaoke = new ObservableCollection<KaraokeItem>(data.Karaoke ?? new());
                }
            }
        }
        catch { /* corrupt file -> start empty */ }
    }

    public static void Save()
    {
        try
        {
            File.WriteAllText(FilePath, Serialize());
        }
        catch { }
        CloudSync.ScheduleUpload();
        RefreshWidgets();
    }

    /// <summary>Redraws the "My lists" home screen widgets after the data changed.</summary>
    static void RefreshWidgets()
    {
#if ANDROID
        TodoLists.Widget.ListsWidget.RefreshAll();
#endif
    }

    /// <summary>Current data in the data.json format.</summary>
    public static string Serialize()
    {
        // reviews from before types existed have no Type: they are beers, and are written as such from now on
        foreach (var b in Beers)
            b.Type ??= Beer.TypeBeer;

        return JsonSerializer.Serialize(new AppData
        {
            Categories = Categories.ToList(),
            Beers = Beers.ToList(),
            Events = Events.ToList(),
            Karaoke = Karaoke.ToList(),
        }, Options);
    }

    public static bool IsEmpty => Categories.Count == 0 && Beers.Count == 0 && Events.Count == 0 && Karaoke.Count == 0;

    /// <summary>Replaces everything with a downloaded backup (main thread only). Pages must be rebuilt afterwards,
    /// because the collections are new objects.</summary>
    public static void ReplaceWith(string json)
    {
        JsonDocument.Parse(json).Dispose();   // refuse anything that is not JSON before touching the file
        File.WriteAllText(FilePath, json);
        Categories = new(); Beers = new(); Events = new(); Karaoke = new();
        Load();
        RefreshWidgets();
    }
}
