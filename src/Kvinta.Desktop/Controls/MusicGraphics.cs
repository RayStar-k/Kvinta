using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using static Kvinta.Desktop.Controls.Ui;

namespace Kvinta.Desktop.Controls;

/// <summary>A decorative interference pattern. Changes with the harmony, not a measured waveform.</summary>
public sealed class MoodArt : Control
{
    private int _seed;
    public void SetSeed(int value)
    {
        if (_seed == value) return;
        _seed = value;
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w == 0 || h == 0) return;
        var start = Brush("MoodInk").Color;
        var end = Brush("AccentInk").Color;
        double phase = _seed * .06;
        for (int line = 0; line < 28; line++)
        {
            double j = line / 27.0;
            Point Sample(double t)
            {
                double amp = Math.Sin(t * Math.PI * .83) * .32;
                double wave = Math.Sin(5.1 * t + j * 2.4 + phase) * .69 +
                              Math.Cos(10.2 * t - j * 2.7 + phase) * .47;
                return new Point(w * t, h * (.62 + wave * amp * .77 + (j - .5) * .205 * t));
            }
            var curve = new StreamGeometry();
            using (var g = curve.Open())
            {
                g.BeginFigure(Sample(0), false);
                for (int i = 1; i <= 82; i++) g.LineTo(Sample(i / 82.0));
                g.EndFigure(false);
            }
            var pen = Mix(start, end, j);
            pen.Opacity = (.24 + Math.Abs(j - .5) * .89) * (Dark ? 1 : .72);
            dc.DrawGeometry(null, new Pen(pen, 1.15), curve);
        }
    }
}

internal sealed class DiscArt : Control
{
    public int Index { get; init; }

    public override void Render(DrawingContext dc)
    {
        double side = Math.Min(Bounds.Width, Bounds.Height);
        var center = new Point(side * .5, side * .5);
        var tint = HueColor(Index % 12);
        var record = Mix(Color.Parse("#0B1018"), tint, .08);
        dc.DrawEllipse(record, new Pen(Mix(record.Color, tint, .35), 1.1), center, side * .477, side * .477);
        for (int i = 0; i < 4; i++)
        {
            double r = side * (.285 + i * .048);
            dc.DrawEllipse(null, new Pen(Mix(record.Color, tint, i % 2 == 0 ? .25 : .13), .7), center, r, r);
        }
        dc.DrawEllipse(new SolidColorBrush(tint), null, center, side * .244, side * .244);
        dc.DrawEllipse(record, null, center, side * .062, side * .062);
    }
}
