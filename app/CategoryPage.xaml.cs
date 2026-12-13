using TodoLists.Models;
using TodoLists.Services;
using TodoLists.Controls;

// >>> If your renamed entry class is not called "Entry", change the name on the right of this alias.
using TodoItem = TodoLists.Models.ListEntry;

namespace TodoLists;

public partial class CategoryPage : ContentPage
{
    readonly Category _category;
    // the CollectionView shows this plain copy: dragging moves rows here only,
    // and the category's real order is updated and saved once, when the finger is lifted
    List<TodoItem> _view = new();
    // entries known to be done: tells a real tap apart from a recycled row re-binding its CheckBox
    readonly HashSet<TodoItem> _knownDone = new();

    public CategoryPage(Category category)
    {
        InitializeComponent();
        _category = category;
        BindingContext = category;
        NormalizeDone();
        Refresh();
        List.HandlerChanged += (_, _) => DragReorder.Attach(List,
            (from, to) =>
            {
                var item = _view[from];
                _view.RemoveAt(from);
                _view.Insert(to, item);
            },
            CommitOrder,
            // done items can't be dragged or dragged over; nothing can be dragged while the list is filtered
            index => Search.IsActive || (index < _view.Count && _view[index].Done));
        UpdateCount();
        UpdateIcon();
    }

    void Refresh()
    {
        _view = _category.Entries.Where(x => Search.Matches(x.Text)).ToList();
        _knownDone.Clear();
        foreach (var x in _view.Where(x => x.Done)) _knownDone.Add(x);
        List.ItemsSource = null;
        List.ItemsSource = _view;
        bool searching = Search.IsActive;
        EmptyTitle.Text = searching ? "No matches" : "Nothing here yet";
        EmptyHint.Text = searching ? "No entry contains all of the search words." : "Tap “Add new” to create an entry.";
    }

    void OnSearchChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>Puts all done entries after the open ones, keeping each group's order (like favourites in the categories list).</summary>
    void NormalizeDone()
    {
        var ordered = _category.Entries.Where(x => !x.Done).Concat(_category.Entries.Where(x => x.Done)).ToList();
        bool changed = false;
        for (int i = 0; i < ordered.Count; i++)
        {
            int cur = _category.Entries.IndexOf(ordered[i]);
            if (cur != i) { _category.Entries.Move(cur, i); changed = true; }
        }
        if (changed) Store.Save();
    }

    /// <summary>Drop: apply the dragged order to the category and save it.</summary>
    void CommitOrder()
    {
        for (int i = 0; i < _view.Count; i++)
        {
            int old = _category.Entries.IndexOf(_view[i]);
            if (old >= 0 && old != i) _category.Entries.Move(old, i);
        }
        Store.Save();
    }

    void UpdateCount() => CountLabel.Text = _category.Summary;

    protected override bool OnBackButtonPressed()
    {
        if (Dialog.IsOpen) { Dialog.Cancel(); return true; }
        return base.OnBackButtonPressed();
    }

    async void OnBack(object? sender, EventArgs e) => await Navigation.PopAsync();

    async void OnAddEntry(object? sender, EventArgs e)
    {
        var text = await Dialog.PromptAsync("New entry", "What needs to be done?", "Type here…", "Add", multiline: true);
        if (string.IsNullOrWhiteSpace(text)) return;

        // new entries go to the end of the open ones, above the done ones
        _category.Entries.Insert(_category.Entries.Count(x => !x.Done), new TodoItem { Text = text });
        Store.Save();
        Refresh();
        UpdateCount();
    }

    void OnToggled(object? sender, CheckedChangedEventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is not TodoItem entry) return;
        // CheckedChanged also fires when a recycled row gets its binding, so act on the data after the
        // binding has settled, and only move the entry when it sits in the wrong group.
        Dispatcher.Dispatch(() =>
        {
            int from = _category.Entries.IndexOf(entry);
            if (from < 0 || entry.Done == _knownDone.Contains(entry)) return;   // nothing really changed
            if (entry.Done) _knownDone.Add(entry); else _knownDone.Remove(entry);
            int open = _category.Entries.Count(x => !x.Done);
            // checked: first of the done ones; unchecked: last of the open ones (just above the done ones)
            bool misplaced = entry.Done ? from < open : from >= open;
            if (misplaced)
            {
                int to = entry.Done ? open : open - 1;
                if (to != from)
                {
                    _category.Entries.Move(from, to);
                    if (Search.IsActive)
                    {
                        // filtered view: move the row to the place it now has among the shown entries
                        int viewTo = _category.Entries.Where(x => Search.Matches(x.Text)).ToList().IndexOf(entry);
                        DragReorder.MoveItem(List, _view, _view.IndexOf(entry), viewTo);
                    }
                    else
                        DragReorder.MoveItem(List, _view, _view.IndexOf(entry), to);   // float the row to its new place
                }
            }
            Store.Save();
            UpdateCount();
        });
    }

    /// <summary>At most 100 characters and 3 lines, with "..." when cut, so the dialog's buttons stay on screen.</summary>
    static string ShortText(string? text, int maxChars = 100, int maxLines = 3)
    {
        var full = (text ?? "").Replace("\r\n", "\n");
        var shortText = string.Join("\n", full.Split('\n').Take(maxLines));
        if (shortText.Length > maxChars) shortText = shortText[..maxChars];
        return shortText.Length < full.Length ? shortText.TrimEnd() + "..." : full;
    }

    async void OnDeleteEntry(object? sender, EventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is not TodoItem entry) return;

        bool ok = await Dialog.ConfirmAsync("Delete entry?", $"“{ShortText(entry.Text)}” will be permanently removed.");
        if (!ok) return;

        _category.Entries.Remove(entry);
        Store.Save();
        Refresh();
        UpdateCount();
    }

    // ---- tap an entry: open its details (long-press starts drag-to-reorder, see DragReorder) ----
    // A native click listener on the card, so it doesn't fight with the drag helper.
    // The CheckBox and the delete button still handle their own taps.

    void OnEntryHandlerChanged(object? sender, EventArgs e)
    {
#if ANDROID
        if (sender is not VisualElement card || card.Handler?.PlatformView is not Android.Views.View view) return;
        if (Cards.TryGetValue(view, out _)) return;     // attach only once per native view
        Cards.Add(view, card);
        view.Clickable = true;
        view.Click += OnEntryClick;
#endif
    }

    async Task OpenEntryAsync(TodoItem entry)
    {
        if (Dialog.IsOpen || Navigation.NavigationStack.LastOrDefault() != this) return;   // ignore double taps
        await Navigation.PushAsync(new EntryEditPage(entry, _category.Name));
    }

#if ANDROID
    // native card view -> its MAUI card; the card's BindingContext is the entry it shows right now (views are recycled)
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Android.Views.View, VisualElement> Cards = new();

    static VisualElement? CardFor(object? sender)
        => sender is Android.Views.View view && Cards.TryGetValue(view, out var card) ? card : null;

    static void OnEntryClick(object? sender, EventArgs e)
    {
        var card = CardFor(sender);
        if (card?.BindingContext is not TodoItem entry) return;
        Element? el = card;
        while (el != null && el is not CategoryPage) el = el.Parent;
        if (el is CategoryPage page) _ = page.OpenEntryAsync(entry);
    }
#endif

    void UpdateIcon()
    {
        var path = _category.ImagePath;
        if (path != null && File.Exists(path))
        {
            HeaderImage.Source = ImageSource.FromStream(() => File.OpenRead(path));
            HeaderImage.IsVisible = true;
        }
        else { HeaderImage.Source = null; HeaderImage.IsVisible = false; }
    }

    async void OnIconTapped(object? sender, TappedEventArgs e)
    {
        var actions = new List<DialogAction> { new("Choose from gallery") };
        if (!string.IsNullOrEmpty(_category.ImageFile))
            actions.Add(new DialogAction("Remove image", Destructive: true));

        int choice = await Dialog.ActionsAsync("Category icon",
            "Pick a picture to show instead of the letter.", "🖼️", actions);

        if (choice == 0) await PickImageAsync();
        else if (choice == 1) RemoveImage();
    }

    async Task PickImageAsync()
    {
        try
        {
            var file = await GalleryPicker.PickImageAsync();
            if (file == null) return;

            var newName = await ImageService.SaveCategoryImageAsync(file, _category.Id);
            var oldName = _category.ImageFile;
            _category.ImageFile = newName;
            Store.Save();
            ImageService.Delete(oldName);
            UpdateIcon();
        }
        catch (Exception)
        {
            await Dialog.AlertAsync("Couldn’t use that image", "Please try a different picture.");
        }
    }

    void RemoveImage()
    {
        var old = _category.ImageFile;
        _category.ImageFile = null;
        Store.Save();
        ImageService.Delete(old);
        UpdateIcon();
    }
}
