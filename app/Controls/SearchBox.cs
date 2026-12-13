namespace TodoLists.Controls;

/// <summary>Quick search field shown above a list: a rounded box with a magnifier, the text field and a clear button.
/// Raises <see cref="QueryChanged"/> on every keystroke; use <see cref="Matches"/> to filter.</summary>
public class SearchBox : ContentView
{
    readonly Entry _entry;
    readonly Button _clear;

    /// <summary>Raised whenever the search text changes.</summary>
    public event EventHandler? QueryChanged;

    public string Query => _entry.Text ?? "";

    /// <summary>True when there is at least one search term.</summary>
    public bool IsActive => Terms(Query).Length > 0;

    public SearchBox()
    {
        _entry = new Entry
        {
            Placeholder = "Search…",
            FontSize = 16,
            HeightRequest = 44,
            Keyboard = Keyboard.Text,
            ReturnType = ReturnType.Search,
            ClearButtonVisibility = ClearButtonVisibility.Never,
            BackgroundColor = Colors.Transparent,
            VerticalOptions = LayoutOptions.Center,
        };
        _entry.SetDynamicResource(Entry.TextColorProperty, "TextMain");
        _entry.SetDynamicResource(Entry.PlaceholderColorProperty, "TextMuted");
        _entry.TextChanged += (_, _) =>
        {
            _clear!.IsVisible = !string.IsNullOrEmpty(_entry.Text);
            QueryChanged?.Invoke(this, EventArgs.Empty);
        };
        _entry.Completed += (_, _) => _entry.Unfocus();

        var icon = new Label { Text = "🔍", FontSize = 15, VerticalOptions = LayoutOptions.Center, Opacity = 0.7 };

        _clear = new Button
        {
            Text = "✕",
            FontSize = 14,
            Padding = 0,
            WidthRequest = 36,
            HeightRequest = 36,
            CornerRadius = 18,
            BackgroundColor = Colors.Transparent,
            VerticalOptions = LayoutOptions.Center,
            IsVisible = false,
        };
        _clear.SetDynamicResource(Button.TextColorProperty, "TextMuted");
        _clear.Clicked += (_, _) => Clear();

        var grid = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 8,
        };
        grid.Add(icon, 0);
        grid.Add(_entry, 1);
        grid.Add(_clear, 2);

        var border = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Padding = new Thickness(14, 0, 4, 0),
            Content = grid,
        };
        border.SetDynamicResource(Border.BackgroundColorProperty, "Surface2");
        Content = border;
    }

    public void Clear()
    {
        _entry.Text = "";
        _entry.Unfocus();
    }

    static string[] Terms(string query)
        => query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>True when <paramref name="text"/> contains every space-separated term of the current query
    /// (case-insensitive). An empty query matches everything.</summary>
    public bool Matches(string? text) => Matches(text, Query);

    public static bool Matches(string? text, string query)
    {
        var terms = Terms(query);
        if (terms.Length == 0) return true;
        text ??= "";
        return terms.All(t => text.Contains(t, StringComparison.CurrentCultureIgnoreCase));
    }
}
