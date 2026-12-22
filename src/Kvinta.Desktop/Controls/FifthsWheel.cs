using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Kvinta.Core.Storage;
using Kvinta.Core.Theory;
using static Kvinta.Desktop.Controls.Ui;

namespace Kvinta.Desktop.Controls;

public sealed class FifthsWheel : Control
{
    private const double Turn = Math.Tau / 12;
    private const double MajorOuter = .875, MinorOuter = .593, HubRadius = .348;
    private static readonly FontFamily Font = new("avares://Avalonia.Fonts.Inter/Assets#Inter");
    private MusicalKey _key;
    private Chord _selected;
    private Chord? _playing, _hovered, _keyboard;
    private Preferences _preferences = new();
    private Point Center => new(Bounds.Width / 2, Bounds.Height / 2);
    private double Radius => Math.Min(Bounds.Width, Bounds.Height) * .495;

    public event Action<Chord>? Picked;
    public event Action<Chord>? Auditioned;
    public event Action<Chord>? VariationsRequested;
    public event Action<Chord?>? TargetChanged;

    public FifthsWheel()
    {
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public void ShowChord(MusicalKey key, Chord chord, Preferences preferences)
    {
        _key = key;
        _selected = chord;
        _preferences = preferences;
        UpdateTarget();
    }

    public void IndicatePlayback(Chord? chord)
    {
        if (chord == _playing) return;
        _playing = chord;
        InvalidateVisual();
    }

    private void UpdateTarget()
    {
        var c = _keyboard ?? _hovered ?? _selected;
        AutomationProperties.SetName(this, $"Кварто-квинтовый круг. {_key.Name}. {_key.Symbol(c)}, {c.Description}");
        TargetChanged?.Invoke(_keyboard ?? _hovered);
        InvalidateVisual();
    }

    private static Chord At(int position, bool minor)
    {
        var major = MusicalKey.Circle[(position + 12) % 12];
        return (minor ? major.Relative : major).Tonic;
    }

    // At the seam of the circle use Gb/Ebm in Db major and C#/A#m in F# major.
    // The pair of symbols and the number of accidentals must always agree.
    internal static (string Major, string Minor, int Signature) Sector(MusicalKey key, int index)
    {
        var major = MusicalKey.Circle[index];
        if (index == 6 && key.Signature == -5) return ("Gb", "Ebm", -6);
        if (index == 7 && key.Signature == 6) return ("C#", "A#m", 7);
        return (major.ToString(), major.Relative.ToString(), major.Signature);
    }

    internal Chord? Hit(Point point)
    {
        var delta = point - Center;
        double radius = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y) / Radius;
        if (radius is < HubRadius or > MajorOuter) return null;
        int position = (int)Math.Round(Math.Atan2(delta.X, -delta.Y) / Turn);
        return At(position, radius < MinorOuter);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var chord = Hit(e.GetPosition(this));
        if (chord == _hovered && _keyboard == null) return;
        _hovered = chord;
        _keyboard = null;
        UpdateTarget();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hovered = null;
        UpdateTarget();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetPosition(this);
        var hit = Hit(point);
        var buttons = e.GetCurrentPoint(this).Properties;
        if (hit is { } chord)
        {
            Focus();
            _keyboard = null;
            _hovered = chord;
            UpdateTarget();
            if (buttons.IsRightButtonPressed) VariationsRequested?.Invoke(chord);
            else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) Auditioned?.Invoke(chord);
            else if (buttons.IsLeftButtonPressed) Picked?.Invoke(chord);
            e.Handled = true;
        }
        else if (((Vector)(point - Center)).Length < Radius * HubRadius && buttons.IsLeftButtonPressed)
        {
            Auditioned?.Invoke(_selected);
            e.Handled = true;
        }
    }

    protected override void OnGotFocus(GotFocusEventArgs e)
    {
        base.OnGotFocus(e);
        if (e.NavigationMethod == NavigationMethod.Tab) _keyboard = _key.Tonic;
        UpdateTarget();
    }

    protected override void OnLostFocus(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        _keyboard = null;
        UpdateTarget();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var chord = _keyboard ?? _hovered ?? _key.Tonic;
        bool minor = chord.Kind == ChordKind.Minor;
        int index = (chord.Root + (minor ? 3 : 0)) * 7 % 12;
        switch (e.Key)
        {
            case Key.Left: _keyboard = At(index - 1, minor); break;
            case Key.Right: _keyboard = At(index + 1, minor); break;
            case Key.Down: _keyboard = At(index, true); break;
            case Key.Up: _keyboard = At(index, false); break;
            case Key.Enter:
                if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) Auditioned?.Invoke(chord);
                else Picked?.Invoke(chord);
                break;
            case Key.Apps: VariationsRequested?.Invoke(chord); break;
            default: return;
        }
        e.Handled = true;
        UpdateTarget();
    }

    private Point Polar(double angle, double radius) =>
        Center + new Vector(Math.Sin(angle), -Math.Cos(angle)) * radius;

    // Insets measured in pixels keep the gaps equally wide across both concentric rings.
    private StreamGeometry Segment(double angle, double inside, double outside, double gap, double corner)
    {
        double a = angle - Turn / 2, b = angle + Turn / 2;
        double innerGap = gap / inside, outerGap = gap / outside;
        double ic = corner / inside, oc = corner / outside;
        var shape = new StreamGeometry();
        using var g = shape.Open();
        g.BeginFigure(Polar(a + outerGap + oc, outside), true);
        g.ArcTo(Polar(b - outerGap - oc, outside), new Size(outside, outside), 0, false, SweepDirection.Clockwise);
        g.QuadraticBezierTo(Polar(b - outerGap, outside), Polar(b - outerGap, outside - corner));
        g.LineTo(Polar(b - innerGap, inside + corner));
        g.QuadraticBezierTo(Polar(b - innerGap, inside), Polar(b - innerGap - ic, inside));
        g.ArcTo(Polar(a + innerGap + ic, inside), new Size(inside, inside), 0, false, SweepDirection.CounterClockwise);
        g.QuadraticBezierTo(Polar(a + innerGap, inside), Polar(a + innerGap, inside + corner));
        g.LineTo(Polar(a + outerGap, outside - corner));
        g.QuadraticBezierTo(Polar(a + outerGap, outside), Polar(a + outerGap + oc, outside));
        g.EndFigure(true);
        return shape;
    }

    public override void Render(DrawingContext dc)
    {
        base.Render(dc);
        double r = Radius;
        if (r < 40) return;
        var normalPen = new Pen(Brush("Edge"), 1);
        var finePen = new Pen(Brush("Line"), 1);
        for (int tick = 0; tick < 144; tick++)
        {
            double angle = tick * Math.Tau / 144;
            bool main = tick % 12 == 0;
            dc.DrawLine(main || tick % 3 == 0 ? normalPen : finePen,
                Polar(angle, .894 * r), Polar(angle, (main ? .93 : tick % 3 == 0 ? .918 : .908) * r));
        }
        for (int i = 0; i < 12; i++)
        {
            double angle = i * Turn;
            var pair = Sector(_key, i);
            int count = pair.Signature;
            string signature = count switch { 0 => "0", > 0 => $"{count}♯", _ => $"{-count}♭" };
            Label(dc, signature, Polar(angle, r * .974), Math.Clamp(r * .05, 11, 15), Brush("Muted"), FontWeight.Medium);
            DrawSector(dc, At(i, false), angle, false, Pretty(pair.Major));
            DrawSector(dc, At(i, true), angle, true, Pretty(pair.Minor));
        }

        dc.DrawEllipse(Brush("Hub"), finePen, Center, r * .331, r * .331);
        var target = _playing ?? _keyboard ?? _hovered ?? _selected;
        var color = Tone(target.Root);
        string symbol = Pretty(_key.Symbol(target));
        Label(dc, symbol, Center - new Vector(0, .13 * r), r * Math.Min(.163, .76 / (symbol.Length + 1)), color, FontWeight.Bold);
        var notes = _key.Notes(target, _preferences.Solfege);
        string composition = Pretty(string.Join("  ", notes));
        Label(dc, composition, Center, Math.Clamp(r * .061, 10, 18), Brush("Body"), FontWeight.Medium, .58 * r);
        Keyboard(dc, target, r * .425);
    }

    private void DrawSector(DrawingContext dc, Chord chord, double angle, bool minor, string symbol)
    {
        double r = Radius;
        double outside = (minor ? MinorOuter : MajorOuter) * r - 1.7;
        double inside = (minor ? HubRadius : MinorOuter) * r + 1.7;
        bool active = _key.Contains(chord);
        bool focused = (_keyboard ?? _hovered) == chord;
        bool selected = (_playing ?? _selected).Triad == chord;
        var tint = HueColor(chord.Root);
        var baseColor = Brush(minor ? "MinorRing" : "MajorRing").Color;
        var fill = Mix(baseColor, tint, selected ? 1 : focused ? .40 : active ? .20 : .025);
        var text = selected ? SolidColorBrush.Parse("#11232B")
            : active || focused ? Tone(chord.Root) : Brush(minor ? "Muted" : "Body");
        var outline = focused ? new Pen(Brush("Ink"), 2) : active && !selected
            ? new Pen(Mix(baseColor, tint, .52), 1.15) : null;
        dc.DrawGeometry(fill, outline, Segment(angle, inside, outside, 1.8, r * .026));
        if (!minor && !selected)
        {
            var accent = Mix(baseColor, tint, active ? .98 : .64);
            dc.DrawGeometry(accent, null, Segment(angle, outside - r * .016, outside, 6, 1.5));
        }
        bool degree = _preferences.ShowDegrees && active && r > 165;
        double size = Math.Clamp(r * (minor ? .078 : .098), minor ? 13 : 16, minor ? 25 : 31);
        var position = Polar(angle, (outside + inside) * .5);
        double maxWidth = (outside + inside) * .214;
        Label(dc, symbol, position - new Vector(0, degree ? r * .031 : 0), size, text,
            minor ? FontWeight.SemiBold : FontWeight.Bold, maxWidth);
        if (degree)
            Label(dc, _key.Degree(chord), position + new Vector(0, r * .059),
                Math.Clamp(r * .049, 10, 15), text, FontWeight.Medium);
    }

    private void Keyboard(DrawingContext dc, Chord chord, double width)
    {
        double w = width / 7, h = width * .28;
        double x = Center.X - width / 2, y = Center.Y + Radius * .069;
        var ink = SolidColorBrush.Parse("#13191D");
        var white = SolidColorBrush.Parse(Dark ? "#E3E9F0" : "#E1E6EC");
        var active = Dark ? Hue(chord.Root) : Tone(chord.Root);
        int[] naturals = [0, 2, 4, 5, 7, 9, 11];
        bool Has(int pitch) => chord.Intervals.Contains((pitch - chord.Root + 12) % 12) ||
            chord.Kind == ChordKind.Add9 && (pitch - chord.Root + 12) % 12 == 2;
        for (int i = 0; i < 7; i++)
            dc.DrawRectangle(Has(naturals[i]) ? active : white, null, new Rect(x + i * w, y, w - 1.4, h), 1.7, 1.7);
        foreach (int i in new[] { 1, 2, 4, 5, 6 })
            dc.DrawRectangle(Has(naturals[i] - 1) ? Hue(chord.Root) : ink, new Pen(ink, 1),
                new Rect(x + i * w - .37 * w, y, .62 * w, h * .61), 1.1, 1.1);
    }

    private static void Label(DrawingContext dc, string text, Point center, double size,
        IBrush ink, FontWeight weight, double maxWidth = double.PositiveInfinity)
    {
        var label = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(Font, FontStyle.Normal, weight), size, ink);
        if (label.Width > maxWidth) label.SetFontSize(size * maxWidth / label.Width);
        dc.DrawText(label, center - new Vector(label.Width / 2, label.Height / 2));
    }
}
