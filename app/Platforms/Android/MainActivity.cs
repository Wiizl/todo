using Android.App;
using Android.Content.PM;
using Android.OS;

namespace TodoLists;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity {
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // before base.OnCreate, which creates the window: a tap on a widget entry opens the app on its category
        if (savedInstanceState == null) TodoLists.Widget.WidgetTapActivity.HandleOpenRequest(Intent);
        base.OnCreate(savedInstanceState);
        TodoLists.Services.GalleryPicker.Register(this);
        TodoLists.Updates.UpdateCheck.RequestNotificationPermission(this);
    }

    protected override void OnResume()
    {
        base.OnResume();
        TodoLists.Updates.UpdateCheck.CheckOnResume(this);   // shows Play's update screen when a new version is out
    }

    protected override void OnNewIntent(Android.Content.Intent? intent)
    {
        base.OnNewIntent(intent);
        TodoLists.Widget.WidgetTapActivity.HandleOpenRequest(intent);
    }
}
