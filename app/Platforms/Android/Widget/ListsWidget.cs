using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.OS;
using Android.Widget;
using TodoLists.Models;
using TodoLists.Services;

namespace TodoLists.Widget;

/// <summary>"My lists" home screen widget: a category picker, a + button that adds an entry to that category,
/// and the category's entries that are not done yet. Tapping an entry's circle marks it done: it leaves the
/// widget but stays in the app.</summary>
[BroadcastReceiver(Label = "My lists", Exported = true)]
[IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
[MetaData(AppWidgetManager.MetaDataAppwidgetProvider, Resource = "@xml/lists_widget_info")]
public class ListsWidget : AppWidgetProvider
{
    internal const string ExtraCategoryId = "todolists.widget.CATEGORY_ID";
    internal const string ExtraEntryId = "todolists.widget.ENTRY_ID";

    const string PrefsName = "lists_widget";
    /// <summary>How long a ticked entry stays in the widget, checked, before it disappears.</summary>
    const int DoneLingerMs = 700;

    /// <summary>Entries ticked in the widget a moment ago: shown checked until <see cref="DoneLingerMs"/> has passed.</summary>
    static readonly HashSet<string> JustDone = new();

    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context == null || appWidgetManager == null || appWidgetIds == null) return;
        Store.EnsureLoaded();
        foreach (var id in appWidgetIds)
            appWidgetManager.UpdateAppWidget(id, Build(context, id));
        appWidgetManager.NotifyAppWidgetViewDataChanged(appWidgetIds, Resource.Id.widget_list);
    }

    public override void OnDeleted(Context? context, int[]? appWidgetIds)
    {
        if (context == null || appWidgetIds == null) return;
        var edit = Prefs(context).Edit()!;
        foreach (var id in appWidgetIds) edit.Remove(CategoryKey(id));
        edit.Apply();
    }

    /// <summary>Redraws every widget on the home screen. Called after each save.</summary>
    public static void RefreshAll()
    {
        try
        {
            var context = Android.App.Application.Context;
            var manager = AppWidgetManager.GetInstance(context);
            var ids = manager?.GetAppWidgetIds(new ComponentName(context, Java.Lang.Class.FromType(typeof(ListsWidget))));
            if (manager == null || ids == null || ids.Length == 0) return;

            foreach (var id in ids)
                manager.UpdateAppWidget(id, Build(context, id));
            manager.NotifyAppWidgetViewDataChanged(ids, Resource.Id.widget_list);
        }
        catch { /* a widget that cannot be redrawn must never break saving */ }
    }

    static RemoteViews Build(Context context, int widgetId)
    {
        var category = CategoryFor(context, widgetId);
        var views = new RemoteViews(context.PackageName, Resource.Layout.widget_lists);
        views.SetTextViewText(Resource.Id.widget_title, category?.Name ?? "No lists yet");
        views.SetTextViewText(Resource.Id.widget_empty, category == null ? "Create a list in the app" : "All done 🎉");

        // entries come from ListsWidgetService; the data uri makes each widget's adapter intent distinct
        var adapter = new Intent(context, typeof(ListsWidgetService));
        adapter.PutExtra(AppWidgetManager.ExtraAppwidgetId, widgetId);
        adapter.SetData(Android.Net.Uri.Parse($"todolists-widget://list/{widgetId}"));
#pragma warning disable CA1422 // the collection-items replacement needs API 31; this one works on every version
        views.SetRemoteAdapter(Resource.Id.widget_list, adapter);
#pragma warning restore CA1422
        views.SetEmptyView(Resource.Id.widget_list, Resource.Id.widget_empty);

        // taps on a row: each row fills in the action (done / open) and its category and entry ids
        var tap = new Intent(context, typeof(WidgetTapActivity));
        tap.SetData(Android.Net.Uri.Parse($"todolists-widget://tap/{widgetId}"));
        tap.AddFlags(ActivityFlags.NewTask);
        views.SetPendingIntentTemplate(Resource.Id.widget_list,
            PendingIntent.GetActivity(context, widgetId, tap, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Mutable));

        views.SetOnClickPendingIntent(Resource.Id.widget_picker, DialogIntent(context, widgetId, WidgetDialogActivity.ActionPick));
        views.SetOnClickPendingIntent(Resource.Id.widget_add, DialogIntent(context, widgetId, WidgetDialogActivity.ActionAdd));
        views.SetOnClickPendingIntent(Resource.Id.widget_empty, OpenAppIntent(context));
        return views;
    }

    static PendingIntent DialogIntent(Context context, int widgetId, string action)
    {
        var intent = new Intent(context, typeof(WidgetDialogActivity)).SetAction(action);
        intent.SetData(Android.Net.Uri.Parse($"todolists-widget://{action}/{widgetId}"));
        intent.PutExtra(AppWidgetManager.ExtraAppwidgetId, widgetId);
        intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTask);
        return PendingIntent.GetActivity(context, widgetId, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }

    internal static PendingIntent OpenAppIntent(Context context)
    {
        var intent = context.PackageManager!.GetLaunchIntentForPackage(context.PackageName!)!;
        return PendingIntent.GetActivity(context, 0, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }

    // ---- which category each widget shows ----

    static ISharedPreferences Prefs(Context context) => context.GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
    static string CategoryKey(int widgetId) => $"category_{widgetId}";

    /// <summary>The category a widget shows: the one picked for it, else the first one (favourites come first).
    /// Main thread only.</summary>
    internal static Category? CategoryFor(Context context, int widgetId)
    {
        Store.EnsureLoaded();
        var id = Prefs(context).GetString(CategoryKey(widgetId), null);
        return Store.Categories.FirstOrDefault(c => c.Id == id) ?? Store.Categories.FirstOrDefault();
    }

    internal static void SetCategory(Context context, int widgetId, string categoryId)
    {
        Prefs(context).Edit()!.PutString(CategoryKey(widgetId), categoryId)!.Apply();
        RefreshAll();
    }

    /// <summary>What a widget lists right now: the open entries, plus any just ticked (shown checked). Main thread only.</summary>
    internal static List<WidgetRow> RowsFor(Context context, int widgetId)
    {
        var category = CategoryFor(context, widgetId);
        if (category == null) return new();
        return category.Entries
            .Where(e => !e.Done || JustDone.Contains(e.Id))
            .Select(e => new WidgetRow(category.Id, e.Id, e.Text, e.Done))
            .ToList();
    }

    /// <summary>Marks an entry done from the widget. It shows checked for a moment, then leaves the widget.</summary>
    internal static void MarkDone(string? categoryId, string? entryId, Action finished)
    {
        Store.EnsureLoaded();
        var entry = Store.Categories.FirstOrDefault(c => c.Id == categoryId)?.Entries.FirstOrDefault(e => e.Id == entryId);
        if (entry == null || entry.Done) { finished(); return; }

        entry.Done = true;
        JustDone.Add(entry.Id);
        Store.Save();   // also redraws the widgets, with the entry checked

        new Handler(Looper.MainLooper!).PostDelayed(() =>
        {
            JustDone.Remove(entry.Id);
            RefreshAll();
            finished();
        }, DoneLingerMs);
    }
}

internal record WidgetRow(string CategoryId, string EntryId, string Text, bool Done);
