using Kvinta.Core.Composition;
using static Kvinta.Sound.Arrangement;

namespace Kvinta.Sound;

public static class RhythmPatterns
{
    private const int Eighth = TicksPerBeat / 2;
    private const int Triplet = TicksPerBeat / 3;
    private const int Sixteenth = TicksPerBeat / 4;

    // Positions are sixteenths from the start of the bar. A stroke can ring across a rest.
    private readonly record struct Stroke(int Position, bool Up, int Length, int Velocity);
    private static readonly Stroke[] Six =
    [
        new(0, false, 430, 97), new(4, false, 196, 87), new(6, true, 410, 69),
        new(10, true, 184, 77), new(12, false, 202, 94), new(14, true, 198, 71)
    ];
    private static readonly Stroke[] Eight =
    [
        new(0, false, 300, 99), new(3, true, 103, 63), new(4, false, 168, 87), new(6, true, 286, 72),
        new(9, true, 99, 67), new(10, false, 170, 91), new(12, false, 290, 95), new(15, true, 103, 69)
    ];

    /// <summary>Four groups of strokes, one per beat. Six uses eighths and Eight uses sixteenths.</summary>
    public static string? StrumGuide(Rhythm rhythm)
    {
        if (rhythm is not (Rhythm.Strum6 or Rhythm.Strum8)) return null;
        int step = rhythm == Rhythm.Strum6 ? 2 : 1;
        var symbols = Enumerable.Repeat("·", 16 / step).ToArray();
        foreach (var hit in rhythm == Rhythm.Strum6 ? Six : Eight)
            symbols[hit.Position / step] = hit.Up ? "↑" : "↓";
        return string.Join("    ", symbols.Chunk(4 / step).Select(beat => string.Join(' ', beat)));
    }

    internal static void Play(List<Note> notes, Session session, int start, int end, int bass, int[] voices)
    {
        var rhythm = session.Rhythm;
        int spread = session.Instrument == Instrument.Guitar ? 13 : 5;
        // Frequent attacks add energy. A slow pad envelope needs less compensation.
        double gain = rhythm switch
        {
            Rhythm.Strum6 => .74,
            Rhythm.Strum8 => .70,
            Rhythm.Shuffle => .66,
            Rhythm.Bossa => .84,
            _ => 1
        };
        if (session.Instrument == Instrument.Pad) gain = (1 + gain) / 2;
        int Velocity(int strength) => (int)Math.Round(strength * gain);

        void Bass(int at, int length, int strength, bool alternate = false)
        {
            int pitch = bass;
            if (alternate)
            {
                // Use the actual fifth, including altered fifths, in the bass register.
                pitch = voices.First(p => (p - bass) % 12 is 6 or 7 or 8);
                while (pitch >= 52) pitch -= 12;
            }
            notes.Add(new(pitch, at, Math.Min(at + length, end), Velocity(strength)));
        }

        void Chord(int at, int length, int strength, bool up = false, bool withBass = false)
        {
            int finish = Math.Min(at + length, end);
            if (withBass) Bass(at, length, strength - 8);
            for (int i = 0; i < voices.Length; i++)
            {
                int voice = up ? voices.Length - 1 - i : i;
                int delay = spread * (i + (withBass ? 1 : 0));
                notes.Add(new(voices[voice], at + delay, finish, Velocity(strength - i * 3)));
            }
        }

        // The meter continues through chord changes. Releases stop at the current chord boundary.
        for (int tick = start; tick < end; tick += TicksPerBeat)
        {
            int beat = tick / TicksPerBeat % rhythm.BeatsPerBar();
            switch (rhythm)
            {
                case Rhythm.Strum6:
                case Rhythm.Strum8:
                    foreach (var hit in rhythm == Rhythm.Strum6 ? Six : Eight)
                    {
                        if (hit.Position / 4 != beat) continue;
                        Chord(tick + hit.Position % 4 * Sixteenth, hit.Length, hit.Velocity, hit.Up, !hit.Up);
                    }
                    break;
                case Rhythm.Reggae:
                    if (beat % 2 == 0 || tick == start) Bass(tick, 344, beat % 2 == 0 ? 96 : 72);
                    Chord(tick + Eighth, 109, beat % 2 == 0 ? 78 : 92, up: true);
                    break;
                case Rhythm.Shuffle:
                    Chord(tick, Triplet * 2 - 30, beat % 2 == 0 ? 92 : 98, withBass: true);
                    Chord(tick + Triplet * 2, Triplet - 35, 67, up: true);
                    break;
                case Rhythm.Bossa:
                    if (beat % 2 == 0)
                        Bass(tick, 603, 88, alternate: beat == 2 && tick != start);
                    else
                        Bass(tick + Eighth, 175, 65, alternate: beat == 3 && tick != start);
                    if (beat == 0) Chord(tick, 528, 79);
                    if (beat == 1) Chord(tick + Eighth, 594, 92);
                    if (beat == 2 && tick == start) Chord(tick, 378, 71);
                    if (beat == 3) Chord(tick, 323, 83);
                    break;
                case Rhythm.Triplets:
                    if (beat % 2 == 0 || tick == start) Bass(tick, beat % 2 == 0 ? 840 : 390, 78);
                    // The bass already supplies the root of a four-note chord.
                    var melody = voices.Length == 3 ? voices : voices.Where(v => v % 12 != bass % 12).ToArray();
                    for (int i = 0; i < 3; i++)
                    {
                        int onset = tick + i * Triplet;
                        int index = beat % 2 == 0 ? i : 2 - i;
                        notes.Add(new(melody[index], onset, onset + Triplet, i == 0 ? 89 : 74));
                    }
                    break;
                case Rhythm.Waltz:
                    if (beat == 0)
                    {
                        Bass(tick, 584, 98);
                        if (end - start == TicksPerBeat) Chord(tick, 320, 61);
                    }
                    else Chord(tick, beat == 1 ? 286 : 220, beat == 1 ? 80 : 68);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(session.Rhythm));
            }
        }
    }
}
