using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;

namespace TodoLists;

/// <summary>Bottom tab bar, each tab with its own navigation stack.</summary>
public class MainTabs : Microsoft.Maui.Controls.TabbedPage
{
    NavigationPage? _previous;

    public MainTabs()
    {
        Children.Add(Wrap(new CategoriesPage(), "My Lists", "📝"));
        Children.Add(Wrap(new BeerPage(), "Reviews", "⭐"));
        Children.Add(Wrap(new KaraokePage(), "Karaoke", "🎤"));
        Children.Add(Wrap(new EventsPage(), "Events", "🎉"));
        Children.Add(Wrap(new AccountPage(), "Backup", "☁️"));

        // no page-by-page scrolling through the tabs in between
        this.On<Microsoft.Maui.Controls.PlatformConfiguration.Android>().SetIsSmoothScrollEnabled(false);
        // no swiping between tabs: a released swipe could leave the line under the tabs stopped part way
        this.On<Microsoft.Maui.Controls.PlatformConfiguration.Android>().SetIsSwipePagingEnabled(false);

        // follow the light/dark palette defined in App.xaml.cs
        SetDynamicResource(BarBackgroundColorProperty, "CardBg");
        SetDynamicResource(SelectedTabColorProperty, "Primary");
        SetDynamicResource(UnselectedTabColorProperty, "TextMuted");

        _previous = CurrentPage as NavigationPage;
        CurrentPageChanged += OnTabChanged;
        Loaded += (_, _) => Dispatcher.Dispatch(ShrinkTabLabels);
        Loaded += (_, _) => Dispatcher.Dispatch(TodoLists.Services.WidgetLaunch.TryOpen);
    }

    /// <summary>Switches to My Lists and shows one category, as asked by a tap in the home screen widget.</summary>
    public async void OpenCategory(string categoryId)
    {
        var category = TodoLists.Services.Store.Categories.FirstOrDefault(c => c.Id == categoryId);
        if (category == null || Children.FirstOrDefault() is not NavigationPage lists) return;

        CurrentPage = lists;
        if (lists.CurrentPage is CategoryPage open && open.BindingContext == category) return;
        await lists.PopToRootAsync(false);
        await lists.PushAsync(new CategoryPage(category), false);
    }

    /// <summary>The tab titles are a little smaller than Android's default (14sp), so all five fit across the screen.</summary>
    const float TabTextSp = 11;

    static void ShrinkTabLabels()
    {
#if ANDROID
        static T? Find<T>(Android.Views.View? v) where T : Android.Views.View
        {
            if (v is T match) return match;
            if (v is Android.Views.ViewGroup g)
                for (int i = 0; i < g.ChildCount; i++)
                    if (Find<T>(g.GetChildAt(i)) is { } found) return found;
            return null;
        }

        var tabs = Find<Google.Android.Material.Tabs.TabLayout>(Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window?.DecorView);
        if (tabs == null) return;
        var metrics = tabs.Resources!.DisplayMetrics!;
        float px = Android.Util.TypedValue.ApplyDimension(Android.Util.ComplexUnitType.Sp, TabTextSp, metrics);
        int pad = (int)Android.Util.TypedValue.ApplyDimension(Android.Util.ComplexUnitType.Dip, 2, metrics);

        // TabLayout puts its own text size back whenever a tab is measured, so change that value too
        try
        {
            var field = Java.Lang.Class.FromType(typeof(Google.Android.Material.Tabs.TabLayout)).GetDeclaredField("tabTextSize");
            field.Accessible = true;
            field.SetFloat(tabs, px);
        }
        catch { /* field not found in this Material version: the per-tab size below still applies */ }

        for (int i = 0; i < tabs.TabCount; i++)
        {
            var view = tabs.GetTabAt(i)?.View;
            if (view == null) continue;
            view.SetPadding(pad, view.PaddingTop, pad, view.PaddingBottom);
            Find<Android.Widget.TextView>(view)?.SetTextSize(Android.Util.ComplexUnitType.Px, px);
        }
        tabs.RequestLayout();
#endif
    }

    async void OnTabChanged(object? sender, EventArgs e)
    {
        var left = _previous;
        var now = CurrentPage as NavigationPage;
        _previous = now;
        if (left == null || now == null || left == now) return;

        // leaving a tab while its Beer/Event edit form is open returns that tab to its list
        if (left.CurrentPage is BeerEditPage or EventEditPage)
            await left.PopToRootAsync(false);

        // short slide-in of the new tab from the side it sits on
        int dir = Children.IndexOf(now) > Children.IndexOf(left) ? 1 : -1;
        try
        {
            now.Opacity = 0;
            now.TranslationX = dir * 80;
            await Task.WhenAll(now.TranslateToAsync(0, 0, 250, Easing.CubicOut), now.FadeToAsync(1, 250));
        }
        finally
        {
            now.TranslationX = 0;
            now.Opacity = 1;
        }
    }

    static NavigationPage Wrap(Page root, string title, string glyph) => new(root)
    {
        Title = title,
        IconImageSource = new FontImageSource { Glyph = glyph, Size = 22 },
    };
}
