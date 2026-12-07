namespace TodoLists.Services;

/// <summary>Opens a category in the app when an entry's text is tapped in the home screen widget.
/// The request waits here until the tabs are on screen (after the splash, or straight away if the app is open).</summary>
public static class WidgetLaunch
{
    static string? _pendingCategoryId;

    /// <summary>True while a widget tap is waiting to be shown: the app then skips its splash screen.</summary>
    public static bool HasPending => _pendingCategoryId != null;

    public static void OpenCategory(string categoryId)
    {
        _pendingCategoryId = categoryId;
        MainThread.BeginInvokeOnMainThread(TryOpen);
    }

    /// <summary>Shows the waiting category, if the tabs are up. MainTabs calls this once it has loaded.</summary>
    public static void TryOpen()
    {
        if (_pendingCategoryId is not { } id) return;
        if (Application.Current?.Windows.FirstOrDefault()?.Page is not MainTabs tabs) return;
        _pendingCategoryId = null;
        tabs.OpenCategory(id);
    }
}
