using TodoLists.Models;
using TodoLists.Services;

namespace TodoLists;

/// <summary>Details of one list entry: the full text, editable, with Save and a copy button.</summary>
public partial class EntryEditPage : ContentPage
{
    readonly ListEntry _entry;

    public EntryEditPage(ListEntry entry, string categoryName)
    {
        InitializeComponent();
        _entry = entry;
        CategoryLabel.Text = categoryName;
        TextEditor.Text = entry.Text;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        KeyboardHelper.Hide();
    }

    static object Res(string key) => Application.Current!.Resources[key];

    /// <summary>Unifies line endings and drops trailing spaces on each line, like the add dialog does.</summary>
    static string Normalize(string? text)
        => string.Join("\n", (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => l.TrimEnd())).Trim();

    async void OnCopyTapped(object? sender, TappedEventArgs e)
        => await ClipboardHelper.CopyAsync(TextEditor.Text);   // the current text, even if not saved yet

    async void OnSave(object? sender, EventArgs e)
    {
        var text = Normalize(TextEditor.Text);
        if (string.IsNullOrEmpty(text))
        {
            TextBorder.Stroke = new SolidColorBrush((Color)Res("Danger"));
            ErrorLabel.Text = "Please enter some text.";
            ErrorLabel.IsVisible = true;
            return;
        }

        _entry.Text = text;
        Store.Save();

        KeyboardHelper.Hide();
        await Navigation.PopAsync();
    }

    async void OnBack(object? sender, EventArgs e)
    {
        KeyboardHelper.Hide();
        await Navigation.PopAsync();
    }

    void OnBackgroundTapped(object? sender, TappedEventArgs e)
    {
        TextEditor.Unfocus();
        KeyboardHelper.Hide();
    }

    void OnFieldFocused(object? sender, FocusEventArgs e)
    {
        TextBorder.Stroke = new SolidColorBrush((Color)Res("Primary"));
        ErrorLabel.IsVisible = false;
    }

    void OnFieldUnfocused(object? sender, FocusEventArgs e) => TextBorder.Stroke = Colors.Transparent;
}
