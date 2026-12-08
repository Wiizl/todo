namespace TodoLists.Services;

public static class ClipboardHelper
{
    /// <summary>Copies the text and shows a short "Copied to clipboard" toast (Android).</summary>
    public static async Task CopyAsync(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        await Clipboard.Default.SetTextAsync(text);
        try { HapticFeedback.Default.Perform(HapticFeedbackType.LongPress); } catch { }
#if ANDROID
        var context = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity ?? Android.App.Application.Context;
        Android.Widget.Toast.MakeText(context, "Copied to clipboard", Android.Widget.ToastLength.Short)?.Show();
#endif
    }
}
