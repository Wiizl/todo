using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Content.Res;
using Android.OS;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using TodoLists.Models;
using TodoLists.Services;

namespace TodoLists.Widget;

/// <summary>The small dialogs the widget opens over the home screen: pick the category, or type a new entry.</summary>
[Activity(Theme = "@android:style/Theme.Translucent.NoTitleBar", Exported = false, ExcludeFromRecents = true,
          NoHistory = true, TaskAffinity = "com.wiizl.todolists.widget",
          WindowSoftInputMode = SoftInput.StateAlwaysVisible | SoftInput.AdjustResize)]
public class WidgetDialogActivity : Activity
{
    internal const string ActionAdd = "todolists.widget.ADD";
    internal const string ActionPick = "todolists.widget.PICK";

    int _widgetId;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Store.EnsureLoaded();
        _widgetId = Intent?.GetIntExtra(AppWidgetManager.ExtraAppwidgetId, AppWidgetManager.InvalidAppwidgetId)
                    ?? AppWidgetManager.InvalidAppwidgetId;

        var category = ListsWidget.CategoryFor(this, _widgetId);
        if (category == null)
        {
            // nothing to pick or add to yet: open the app to create a list
            Toast.MakeText(this, "Create a list in the app first", ToastLength.Short)?.Show();
            var launch = PackageManager!.GetLaunchIntentForPackage(PackageName!);
            if (launch != null) StartActivity(launch);
            Finish();
            return;
        }

        if (Intent?.Action == ActionAdd) ShowAdd(category);
        else ShowPicker(category);
    }

    /// <summary>System dialog colours, following the phone's light or dark mode.</summary>
    int DialogTheme => (Resources!.Configuration!.UiMode & UiMode.NightMask) == UiMode.NightYes
        ? Android.Resource.Style.ThemeDeviceDefaultDialogAlert
        : Android.Resource.Style.ThemeDeviceDefaultLightDialogAlert;

    void ShowPicker(Category current)
    {
        var categories = Store.Categories.ToList();
        var names = categories.Select(c => c.Name).ToArray();

        var dialog = new AlertDialog.Builder(this, DialogTheme)
            .SetTitle("Show list")!
            .SetSingleChoiceItems(names, categories.IndexOf(current), (s, e) =>
            {
                ListsWidget.SetCategory(this, _widgetId, categories[e.Which].Id);
                (s as IDialogInterface)?.Dismiss();
            })!
            .SetNegativeButton("Cancel", (s, e) => { })!
            .Create()!;
        dialog.DismissEvent += (_, _) => Finish();
        dialog.Show();
    }

    void ShowAdd(Category category)
    {
        float density = Resources!.DisplayMetrics!.Density;
        int pad = (int)(20 * density);

        var input = new EditText(this)
        {
            Hint = "What needs to be done?",
            ImeOptions = ImeAction.Done,
        };
        input.SetSingleLine(true);
        input.InputType = Android.Text.InputTypes.ClassText | Android.Text.InputTypes.TextFlagCapSentences;

        var frame = new FrameLayout(this);
        frame.SetPadding(pad, pad / 2, pad, 0);
        frame.AddView(input);

        var dialog = new AlertDialog.Builder(this, DialogTheme)
            .SetTitle($"New entry in {category.Name}")!
            .SetView(frame)!
            .SetPositiveButton("Add", (s, e) => Add(category, input.Text))!
            .SetNegativeButton("Cancel", (s, e) => { })!
            .Create()!;

        input.EditorAction += (_, e) =>
        {
            if (e.ActionId != ImeAction.Done) { e.Handled = false; return; }
            Add(category, input.Text);
            dialog.Dismiss();
        };
        dialog.DismissEvent += (_, _) => Finish();
        dialog.Window?.SetSoftInputMode(SoftInput.StateAlwaysVisible);
        dialog.Show();
        input.RequestFocus();
    }

    static void Add(Category category, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        category.Entries.Add(new ListEntry { Text = text.Trim() });
        Store.Save();   // also redraws the widgets
    }
}
