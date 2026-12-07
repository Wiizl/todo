using System.Globalization;
using System.Text.Json.Serialization;

namespace TodoLists.Models;

/// <summary>A review (beer, shots or a place). The class keeps its old name so data.json stays the same.</summary>
/// <summary>One section of the Reviews list: all reviews of one type.</summary>
public class ReviewGroup(string type, string name, IEnumerable<Beer> items) : List<Beer>(items)
{
    public string Type { get; } = type;
    public string Header { get; } = $"{Beer.IconFor(type)}  {name}";
}

public class Beer
{
    public const string TypeBeer = "beer";
    public const string TypeShots = "shots";
    public const string TypePlace = "place";

    public string Id { get; set; } = Guid.NewGuid().ToString();

    /// <summary>beer / shots / place. Missing in older data: treated as beer, and written as beer on the next save.</summary>
    public string? Type { get; set; }

    public string Title { get; set; } = "";
    public string Comment { get; set; } = "";
    public double? MarisRating { get; set; }   // 0.00 - 10.00, null = not rated yet (the star picker sets it in steps of 1, i.e. half a star)
    public double? IneseRating { get; set; }

    [JsonIgnore]
    public string EffectiveType => Type is TypeShots or TypePlace ? Type : TypeBeer;

    [JsonIgnore]
    public string TypeIcon => IconFor(EffectiveType);

    public static string IconFor(string type) => type switch
    {
        TypeShots => "🥃",
        TypePlace => "🏠",
        _ => "🍺",
    };

    [JsonIgnore]
    public string RatingsText => $"Māris {Fmt(MarisRating)}  ·  Inese {Fmt(IneseRating)}";

    public static string Fmt(double? rating)
        => rating.HasValue ? rating.Value.ToString("0.00", CultureInfo.InvariantCulture) : "–";
}
