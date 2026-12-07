using Android.App;
using Android.Content;
using Android.OS;

namespace TodoLists.Widget;

/// <summary>Receives taps on an entry in the widget: the circle marks it done, the text opens the app on its
/// category. Has no window and closes at once. A list row can only have one kind of tap target, and opening
/// the app needs an activity, so marking done comes through here too.</summary>
[Activity(Theme = "@android:style/Theme.NoDisplay", Exported = false, ExcludeFromRecents = true,
          NoHistory = true, TaskAffinity = "com.wiizl.todolists.widget")]
public class WidgetTapActivity : Activity
{
    internal const string ActionDone = "todolists.widget.DONE";
    internal const string ActionOpen = "todolists.widget.OPEN";
    /// <summary>Extra on the intent that starts MainActivity: the id of the category to show.</summary>
    internal const string ExtraOpenCategory = "todolists.widget.OPEN_CATEGORY";

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var categoryId = Intent?.GetStringExtra(ListsWidget.ExtraCategoryId);

        if (Intent?.Action == ActionDone)
        {
            ListsWidget.MarkDone(categoryId, Intent.GetStringExtra(ListsWidget.ExtraEntryId), () => { });
        }
        else if (Intent?.Action == ActionOpen && PackageManager!.GetLaunchIntentForPackage(PackageName!) is { } launch)
        {
            // ClearTop + SingleTop hand the request to a running MainActivity through OnNewIntent
            launch.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
            launch.PutExtra(ExtraOpenCategory, categoryId);
            StartActivity(launch);
        }
        Finish();
    }

    /// <summary>Called by MainActivity with the intent it was started with: asks the app to show the category
    /// the widget's entry belongs to.</summary>
    internal static void HandleOpenRequest(Intent? intent)
    {
        var id = intent?.GetStringExtra(ExtraOpenCategory);
        if (string.IsNullOrEmpty(id)) return;
        intent!.RemoveExtra(ExtraOpenCategory);
        TodoLists.Services.WidgetLaunch.OpenCategory(id);
    }
}
