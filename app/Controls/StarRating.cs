using Microsoft.Maui.Graphics;

namespace TodoLists.Controls;

/// <summary>Five tappable stars with half-star steps. Value is in stars (0.5 – 5), null = not rated.
/// Tap or drag to pick; tapping the current value again clears it.</summary>
public class StarRating : GraphicsView
{
    public const int StarCount = 5;

    public static readonly BindableProperty ValueProperty = BindableProperty.Create(
        nameof(Value), typeof(double?), typeof(StarRating), null,
        propertyChanged: (b, _, _) => ((StarRating)b).Invalidate());

    public double? Value
    {
        get => (double?)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Raised when the user changes the value (not when it is set from code).</summary>
    public event EventHandler? ValueChanged;

    double? _valueAtStart;
    bool _moved;

    public StarRating()
    {
        HeightRequest = 44;
        WidthRequest = StarCount * 44;
        HorizontalOptions = LayoutOptions.Start;
        BackgroundColor = Colors.Transparent;
        Drawable = new StarDrawable(this);

        StartInteraction += (_, e) =>
        {
            _valueAtStart = Value;
            _moved = false;
            if (e.Touches.Length > 0) Pick(e.Touches[0].X, fromDrag: false);
        };
        DragInteraction += (_, e) =>
        {
            if (e.Touches.Length > 0) Pick(e.Touches[0].X, fromDrag: true);
        };
        EndInteraction += (_, _) =>
        {
            // a plain tap on the value that was already selected clears the rating
            if (!_moved && _valueAtStart.HasValue && Value.HasValue && Math.Abs(_valueAtStart.Value - Value.Value) < 0.01)
                SetByUser(null);
        };
    }

    double StarWidth => (Width > 0 ? Width : WidthRequest) / StarCount;

    void Pick(float x, bool fromDrag)
    {
        double halves = Math.Ceiling(x / StarWidth * 2);
        double v = Math.Clamp(halves / 2, 0.5, StarCount);
        if (fromDrag && Value.HasValue && Math.Abs(Value.Value - v) < 0.01) return;
        if (fromDrag) _moved = true;
        if (Value.HasValue && Math.Abs(Value.Value - v) < 0.01) return;
        SetByUser(v);
    }

    void SetByUser(double? v)
    {
        Value = v;
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    sealed class StarDrawable(StarRating owner) : IDrawable
    {
        static readonly Color Gold = Color.FromArgb("#F5B301");

        public void Draw(ICanvas canvas, RectF rect)
        {
            Color empty = Colors.Gray;
            if (Application.Current is { } app && app.Resources.TryGetValue("TextMuted", out var c) && c is Color col)
                empty = col;
            double value = owner.Value ?? 0;
            float w = rect.Width / StarCount;
            float r = Math.Min(w, rect.Height) / 2 - 3;

            for (int i = 0; i < StarCount; i++)
            {
                float cx = rect.X + w * i + w / 2, cy = rect.Center.Y;
                var path = Star(cx, cy, r);
                double fill = Math.Clamp(value - i, 0, 1);

                if (fill > 0)
                {
                    canvas.SaveState();
                    canvas.ClipRectangle(cx - r, cy - r, (float)(2 * r * fill), 2 * r);
                    canvas.FillColor = Gold;
                    canvas.FillPath(path);
                    canvas.RestoreState();
                }

                canvas.StrokeColor = fill > 0 ? Gold : empty;
                canvas.StrokeSize = 2;
                canvas.StrokeLineJoin = LineJoin.Round;
                canvas.DrawPath(path);
            }
        }

        static PathF Star(float cx, float cy, float r)
        {
            var p = new PathF();
            float inner = r * 0.45f;
            for (int k = 0; k < 10; k++)
            {
                double a = -Math.PI / 2 + k * Math.PI / 5;
                float rr = k % 2 == 0 ? r : inner;
                float x = cx + (float)(rr * Math.Cos(a)), y = cy + (float)(rr * Math.Sin(a));
                if (k == 0) p.MoveTo(x, y); else p.LineTo(x, y);
            }
            p.Close();
            return p;
        }
    }
}
