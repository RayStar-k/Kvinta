using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Kvinta.Core.Composition;
using Kvinta.Sound;
using static Kvinta.Desktop.Controls.Ui;

namespace Kvinta.Desktop.Controls;

/// <summary>One bar on the tonic, rendered from the same note events as the player.</summary>
internal sealed class RhythmStrip : Control
{
    private readonly Arrangement _bar;
    private readonly int[] _pitches;
    private double? _position;

    public RhythmStrip(Session session, Rhythm rhythm)
    {
        var tonic = new Step(session.Key.Tonic, rhythm.BeatsPerBar());
        _bar = new Arrangement(session with { Steps = [tonic], Selected = 0, Rhythm = rhythm });
        _pitches = _bar.Notes.Select(n => n.Midi).Distinct().OrderDescending().ToArray();
        Height = 30;
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        IsHitTestVisible = false;
    }

    public void ShowBeat(double? beat)
    {
        var position = beat % _bar.Session.TotalBeats / _bar.Session.TotalBeats;
        if (_position == position) return;
        _position = position;
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        double width = Bounds.Width;
        if (width < 10) return;
        double row = (Bounds.Height - 4) / _pitches.Length;
        var line = new Pen(Brush("Edge"));
        for (int i = 0; i <= _bar.Session.TotalBeats; i++)
        {
            double x = i * width / _bar.Session.TotalBeats;
            dc.DrawLine(line, new Point(x, 0), new Point(x, Bounds.Height));
        }
        foreach (var note in _bar.Notes)
        {
            int pitch = Array.IndexOf(_pitches, note.Midi);
            var ink = Brush(note.Midi < 53 ? "MoodInk" : "AccentInk");
            double x = note.Start * width / _bar.Ticks;
            double length = (note.End - note.Start) * width / _bar.Ticks;
            dc.DrawRectangle(ink, null, new Rect(x + 1, 3 + pitch * row, Math.Max(1, length - 2), row - 2), 1.4, 1.4);
        }
        if (_position is { } cursor)
        {
            double x = cursor * width;
            dc.DrawLine(new Pen(Brush("Ink"), 2), new Point(x, 0), new Point(x, Bounds.Height));
        }
    }
}
