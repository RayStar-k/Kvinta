using Android.Content;
using Android.Graphics;
using Android.Views;
using Kvinta.Core.Theory;
using static Kvinta.Mobile.Palette;

namespace Kvinta.Mobile;

internal static class Palette
{
    internal static readonly Color CanvasColor = Color.ParseColor("#131619"),
        PanelColor = Color.ParseColor("#191D21"), Soft = Color.ParseColor("#24292E"),
        Ink = Color.ParseColor("#F5F7F9"), Body = Color.ParseColor("#CED5DC"),
        Muted = Color.ParseColor("#A0AAB5"), Mint = Color.ParseColor("#70E8C6"),
        Dark = Color.ParseColor("#0E302B"), Indigo = Color.ParseColor("#C3BEFF");
    private static readonly Color[] Hues = new[]
    {
        "#70E8C6", "#FF9382", "#98AEFF", "#F8C668", "#E39CF4", "#B6E47A",
        "#FF899C", "#76CAFA", "#FFA574", "#B9A1FF", "#E4DF70", "#F297C2"
    }.Select(Color.ParseColor).ToArray();

    internal static Color Hue(Chord chord) => Hues[chord.Root];
    internal static Color Blend(Color a, Color b, float amount)
    {
        int Mix(int x, int y) => (int)(x + (y - x) * amount);
        return Color.Rgb(Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B));
    }
}

internal sealed class FifthsWheel : View
{
    private readonly Paint _paint = new(PaintFlags.AntiAlias) { TextAlign = Paint.Align.Center };
    private readonly RectF _bounds = new();
    private MusicalKey _key;
    private Chord _chord;
    private bool _solfege;
    private Chord? _touch;
    private const float Outer = .936f, Middle = .635f, Inner = .372f;
    private float Radius => Math.Min(Width, Height) * .5f;

    public FifthsWheel(Context context, Action<Chord> add, Action<Chord> preview, Action<Chord> menu)
        : base(context)
    {
        Click += (_, _) =>
        {
            if (_touch is { } hit) add(hit);
            else preview(_chord);
        };
        LongClick += (_, e) =>
        {
            e.Handled = true;
            menu(_touch ?? _chord);
        };
    }

    public void Show(MusicalKey key, Chord chord, bool solfege)
    {
        _key = key;
        _chord = chord;
        _solfege = solfege;
        ContentDescription = $"Кварто-квинтовый круг. {key.Name}. {key.Symbol(chord)}, {chord.Description}";
        Invalidate();
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        int width = MeasureSpec.GetSize(widthMeasureSpec);
        int limit = (int)(425 * Resources!.DisplayMetrics!.Density);
        SetMeasuredDimension(width, Math.Min(width, limit));
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e == null) return false;
        if (e.ActionMasked == MotionEventActions.Down)
        {
            float x = e.GetX() - Width / 2f, y = e.GetY() - Height / 2f;
            float radius = MathF.Sqrt(x * x + y * y) / Radius;
            if (radius > 1) return false;
            int index = (12 + (int)Math.Round(Math.Atan2(x, -y) * 6 / Math.PI)) % 12;
            var major = MusicalKey.Circle[index];
            _touch = radius < Inner ? null : (radius < Middle ? major.Relative : major).Tonic;
        }
        return base.OnTouchEvent(e);
    }

    protected override void OnDraw(Canvas canvas)
    {
        float r = Radius;
        if (r <= 0) return;
        canvas.Save();
        canvas.Translate(Width / 2f, Height / 2f);
        canvas.Scale(r, r);

        // Angles start at twelve o'clock. Use a unit circle so touch and drawing share boundaries.
        for (int i = 0; i < 12; i++)
        {
            float degrees = 30 * i - 90;
            float angle = degrees * MathF.PI / 180;
            float x = MathF.Cos(angle), y = MathF.Sin(angle);
            var pair = MusicalKey.Circle[i];
            (string major, string minor, int count) = (i, _key.Signature) switch
            {
                (6, -5) => ("Gb", "Ebm", -6),
                (7, 6) => ("C#", "A#m", 7),
                _ => (pair.ToString(), pair.Relative.ToString(), pair.Signature)
            };
            string signature = count switch { 0 => "0", > 0 => $"{count}♯", _ => $"{-count}♭" };
            Text(canvas, signature, x * .973f, y * .973f, .059f, Muted);
            Sector(canvas, pair.Tonic, major, degrees, x, y, false);
            Sector(canvas, pair.Relative.Tonic, minor, degrees, x, y, true);
        }
        _paint.Color = PanelColor;
        canvas.DrawCircle(0, 0, Inner - .02f, _paint);
        Text(canvas, _key.Symbol(_chord), 0, -.141f, .17f, Hue(_chord), .54f, true);
        Text(canvas, string.Join("  ", _key.Notes(_chord, _solfege)), 0, .003f, .073f, Body, .625f);
        DrawPiano(canvas);
        canvas.Restore();
    }

    private void Sector(Canvas canvas, Chord chord, string label, float degrees, float x, float y, bool minor)
    {
        float inside = minor ? Inner : Middle, outside = minor ? Middle : Outer;
        float mid = (inside + outside) * .5f;
        bool active = _key.Contains(chord), selected = _chord.Triad == chord;
        var tint = Hue(chord);
        var fill = selected ? tint : Blend(minor ? PanelColor : Soft, tint, active ? .20f : .03f);
        var ink = selected ? CanvasColor : active ? tint : minor ? Muted : Body;
        _paint.SetStyle(Paint.Style.Stroke!);
        _paint.StrokeWidth = outside - inside - .017f;
        _bounds.Set(-mid, -mid, mid, mid);
        _paint.Color = fill;
        canvas.DrawArc(_bounds, degrees - 14, 28, false, _paint);
        if (!minor)
        {
            _paint.Color = active || selected ? tint : Blend(fill, tint, .62f);
            _paint.StrokeWidth = .018f;
            _bounds.Set(-.924f, -.924f, .924f, .924f);
            canvas.DrawArc(_bounds, degrees - 13.8f, 27.6f, false, _paint);
        }
        _paint.SetStyle(Paint.Style.Fill!);
        Text(canvas, label, mid * x, mid * y - (active ? .036f : 0), minor ? .085f : .109f,
            ink, mid * .437f, true);
        if (active) Text(canvas, _key.Degree(chord), mid * x, mid * y + .064f, .059f, ink);
    }

    private void DrawPiano(Canvas canvas)
    {
        bool Active(int note)
        {
            foreach (var interval in _chord.Intervals)
                if ((_chord.Root + interval) % 12 == note) return true;
            return false;
        }
        ReadOnlySpan<int> naturals = [0, 2, 4, 5, 7, 9, 11];
        for (int i = 0; i < 7; i++)
        {
            _paint.Color = Active(naturals[i]) ? Hue(_chord) : Body;
            var x = (i - 3.5f) * .066f;
            canvas.DrawRoundRect(x, .085f, x + .058f, .22f, .007f, .007f, _paint);
        }
        for (int i = 1; i < 7; i++)
        {
            if (i == 3) continue;
            var x = (i - 3.5f) * .066f - .004f;
            _paint.Color = CanvasColor;
            canvas.DrawRect(x - .022f, .085f, x + .022f, .167f, _paint);
            if (!Active(naturals[i] - 1)) continue;
            _paint.Color = Hue(_chord);
            canvas.DrawRect(x - .014f, .085f, x + .014f, .159f, _paint);
        }
    }

    private void Text(Canvas canvas, string text, float x, float y, float size, Color ink,
        float max = 1, bool bold = false)
    {
        // Keep glyph metrics in pixels even when drawing geometry in normalized coordinates.
        canvas.Save();
        float r = Radius;
        canvas.Scale(1 / r, 1 / r);
        _paint.Color = ink;
        _paint.FakeBoldText = bold;
        _paint.TextSize = size * r;
        float width = _paint.MeasureText(text);
        if (width > r * max) _paint.TextSize *= r * max / width;
        canvas.DrawText(text, x * r, y * r - (_paint.Ascent() + _paint.Descent()) * .5f, _paint);
        canvas.Restore();
    }
}
