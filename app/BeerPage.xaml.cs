using TodoLists.Models;
using TodoLists.Services;

namespace TodoLists;

public partial class BeerPage : ContentPage
{
    public BeerPage()
    {
        InitializeComponent();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Refresh();
    }

    protected override bool OnBackButtonPressed()
    {
        if (Dialog.IsOpen) { Dialog.Cancel(); return true; }
        return base.OnBackButtonPressed();
    }

    void Refresh()
    {
        BeerList.ItemsSource = null;
        // grouped by type: beer, then shots, then places; empty groups are left out
        BeerList.ItemsSource = new[]
            {
                (Beer.TypeBeer, "Beer"),
                (Beer.TypeShots, "Shots"),
                (Beer.TypePlace, "Places"),
            }
            .Select(g => new ReviewGroup(g.Item1, g.Item2, Store.Beers.Where(b => b.EffectiveType == g.Item1 && Search.Matches(b.Title))))
            .Where(g => g.Count > 0)
            .ToList();
        int n = Store.Beers.Count;
        SubtitleLabel.Text = n == 0 ? "Nothing rated yet" : n == 1 ? "1 review" : $"{n} reviews";
        bool searching = Search.IsActive;
        EmptyTitle.Text = searching ? "No matches" : "No reviews yet";
        EmptyHint.Text = searching ? "No review contains all of the search words." : "Tap “Add review” to rate your first one.";
    }

    void OnSearchChanged(object? sender, EventArgs e) => Refresh();

    async void OnAddBeer(object? sender, EventArgs e)
        => await Navigation.PushAsync(new BeerEditPage(new Beer(), isNew: true));

    async void OnBeerClicked(object? sender, EventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is Beer b)
            await Navigation.PushAsync(new BeerEditPage(b, isNew: false));
    }

    async void OnDeleteBeer(object? sender, EventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is not Beer b) return;

        bool ok = await Dialog.ConfirmAsync("Delete review?",
            $"“{b.Title}” and its ratings will be permanently removed.");
        if (!ok) return;

        Store.Beers.Remove(b);
        Store.Save();
        Refresh();
    }
}
