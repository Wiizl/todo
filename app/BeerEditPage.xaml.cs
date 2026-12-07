using System.Globalization;
using TodoLists.Controls;
using TodoLists.Models;
using TodoLists.Services;

namespace TodoLists;

public partial class BeerEditPage : ContentPage
{
    readonly Beer _beer;
    readonly bool _isNew;
    string _type;

    public BeerEditPage(Beer beer, bool isNew)
    {
        InitializeComponent();
        _beer = beer;
        _isNew = isNew;
        _type = beer.EffectiveType;

        HeaderLabel.Text = isNew ? "New review" : "Edit review";
        TitleEntry.Text = beer.Title;
        CommentEditor.Text = beer.Comment;

        // ratings are stored as 0–10; each star is 2 points, so half a star is 1 point
        MarisStars.Value = ToStars(beer.MarisRating);
        IneseStars.Value = ToStars(beer.IneseRating);
        UpdateRatingLabels();
        UpdateTypeTiles();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        KeyboardHelper.Hide();
    }

    static object Res(string key) => Application.Current!.Resources[key];

    static double? ToStars(double? rating) => rating.HasValue ? Math.Clamp(rating.Value, 0, 10) / 2 : null;

    static double? FromStars(double? stars) => stars.HasValue ? Math.Round(stars.Value * 2, 2) : null;

    /// <summary>The stored rating, kept as it was (e.g. 7.35) unless the stars were changed.</summary>
    static double? RatingFor(StarRating stars, double? original)
        => original.HasValue && stars.Value.HasValue && Math.Abs(ToStars(original)!.Value - stars.Value.Value) < 0.001
            ? original
            : FromStars(stars.Value);

    void UpdateRatingLabels()
    {
        MarisValue.Text = Beer.Fmt(RatingFor(MarisStars, _beer.MarisRating));
        IneseValue.Text = Beer.Fmt(RatingFor(IneseStars, _beer.IneseRating));
    }

    void OnStarsChanged(object? sender, EventArgs e)
    {
        UpdateRatingLabels();
        ErrorLabel.IsVisible = false;
        TitleEntry.Unfocus();
        CommentEditor.Unfocus();
        KeyboardHelper.Hide();
    }

    void OnTypeTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is string type)
        {
            _type = type;
            UpdateTypeTiles();
        }
    }

    void UpdateTypeTiles()
    {
        var primary = new SolidColorBrush((Color)Res("Primary"));
        TypeBeer.Stroke = _type == Beer.TypeBeer ? primary : Colors.Transparent;
        TypeShots.Stroke = _type == Beer.TypeShots ? primary : Colors.Transparent;
        TypePlace.Stroke = _type == Beer.TypePlace ? primary : Colors.Transparent;
        TitleEntry.Placeholder = _type switch
        {
            Beer.TypeShots => "Drink name",
            Beer.TypePlace => "Place name",
            _ => "Beer name",
        };
    }

    void Mark(Border border, bool error)
        => border.Stroke = error ? new SolidColorBrush((Color)Res("Danger")) : Colors.Transparent;

    async void OnSave(object? sender, EventArgs e)
    {
        var title = TitleEntry.Text?.Trim();
        Mark(TitleBorder, string.IsNullOrEmpty(title));

        if (string.IsNullOrEmpty(title))
        {
            ShowError("Please enter a title.");
            return;
        }

        _beer.Type = _type;
        _beer.Title = title;
        _beer.Comment = CommentEditor.Text?.Trim() ?? "";
        _beer.MarisRating = RatingFor(MarisStars, _beer.MarisRating);
        _beer.IneseRating = RatingFor(IneseStars, _beer.IneseRating);

        if (_isNew) Store.Beers.Add(_beer);
        Store.Save();

        KeyboardHelper.Hide();
        await Navigation.PopAsync();
    }

    void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }

    async void OnBack(object? sender, EventArgs e)
    {
        KeyboardHelper.Hide();
        await Navigation.PopAsync();
    }

    void OnBackgroundTapped(object? sender, TappedEventArgs e)
    {
        TitleEntry.Unfocus();
        CommentEditor.Unfocus();
        KeyboardHelper.Hide();
    }

    void OnFieldFocused(object? sender, FocusEventArgs e)
    {
        if ((sender as VisualElement)?.Parent is Border b)
            b.Stroke = new SolidColorBrush((Color)Res("Primary"));
        ErrorLabel.IsVisible = false;
    }

    void OnFieldUnfocused(object? sender, FocusEventArgs e)
    {
        if ((sender as VisualElement)?.Parent is Border b)
            b.Stroke = Colors.Transparent;
    }
}
