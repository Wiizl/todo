using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.OS;
using Android.Widget;

namespace TodoLists.Widget;

/// <summary>Supplies the rows of each widget's list.</summary>
[Service(Permission = "android.permission.BIND_REMOTEVIEWS", Exported = false)]
public class ListsWidgetService : RemoteViewsService
{
    public override IRemoteViewsFactory? OnGetViewFactory(Intent? intent) =>
        new Factory(ApplicationContext!, intent?.GetIntExtra(AppWidgetManager.ExtraAppwidgetId, AppWidgetManager.InvalidAppwidgetId)
                                         ?? AppWidgetManager.InvalidAppwidgetId);

    class Factory : Java.Lang.Object, IRemoteViewsFactory
    {
        readonly Context _context;
        readonly int _widgetId;
        List<WidgetRow> _rows = new();

        public Factory(Context context, int widgetId) { _context = context; _widgetId = widgetId; }

        public void OnCreate() { }
        public void OnDestroy() { }

        /// <summary>Runs on a binder thread: the store is read on the main thread, which owns it.</summary>
        public void OnDataSetChanged()
        {
            if (Looper.MyLooper() == Looper.MainLooper)
            {
                _rows = ListsWidget.RowsFor(_context, _widgetId);
                return;
            }

            List<WidgetRow>? rows = null;
            using var ready = new ManualResetEventSlim();
            new Handler(Looper.MainLooper!).Post(() =>
            {
                try { rows = ListsWidget.RowsFor(_context, _widgetId); }
                catch { }
                finally { ready.Set(); }
            });
            if (ready.Wait(3000) && rows != null) _rows = rows;
        }

        public int Count => _rows.Count;
        public int ViewTypeCount => 1;
        public bool HasStableIds => false;
        public long GetItemId(int position) => position;
        public RemoteViews? LoadingView => null;

        public RemoteViews? GetViewAt(int position)
        {
            var views = new RemoteViews(_context.PackageName, Resource.Layout.widget_item);
            if (position < 0 || position >= _rows.Count) return views;
            var row = _rows[position];

            views.SetTextViewText(Resource.Id.widget_item_text, row.Text);
            views.SetImageViewResource(Resource.Id.widget_item_check,
                row.Done ? Resource.Drawable.widget_ic_checked : Resource.Drawable.widget_ic_circle);
            if (row.Done)
                views.SetTextColor(Resource.Id.widget_item_text, new Android.Graphics.Color(_context.GetColor(Resource.Color.widget_text_muted)));

            views.SetOnClickFillInIntent(Resource.Id.widget_item_check, Tap(WidgetTapActivity.ActionDone, row));
            views.SetOnClickFillInIntent(Resource.Id.widget_item_text, Tap(WidgetTapActivity.ActionOpen, row));
            return views;
        }

        static Intent Tap(string action, WidgetRow row)
        {
            var fill = new Intent(action);
            fill.PutExtra(ListsWidget.ExtraCategoryId, row.CategoryId);
            fill.PutExtra(ListsWidget.ExtraEntryId, row.EntryId);
            return fill;
        }
    }
}
