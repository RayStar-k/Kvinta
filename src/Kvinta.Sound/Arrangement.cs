using System.Collections.Immutable;
using Kvinta.Core.Composition;
using Kvinta.Core.Theory;

namespace Kvinta.Sound;

public readonly record struct Note(int Midi, int Start, int End, int Velocity);

/// <summary>One performance shared by MIDI export and the audio renderer. Times are musical ticks.</summary>
public sealed class Arrangement
{
    public const int TicksPerBeat = 480;
    public Session Session { get; }
    public ImmutableArray<Note> Notes { get; }
    public ImmutableArray<int> StepStarts { get; }
    public int Ticks => Session.TotalBeats * TicksPerBeat;

    public Arrangement(Session session)
    {
        Session = session.Validate();
        if (session.Steps.IsEmpty) throw new InvalidOperationException("Сначала добавьте хотя бы один аккорд.");
        List<Note> notes = [];
        List<int> starts = [];
        int tick = 0;
        int[] previous = [60, 64, 67];
        foreach (var step in session.Steps)
        {
            starts.Add(tick);
            var voices = Voice(step.Chord, previous);
            int bassBase = session.Instrument == Instrument.Guitar ? 40 : 36;
            int bass = bassBase + (step.Chord.Root + 12 - bassBase % 12) % 12;
            var pitches = new[] { bass }.Concat(voices).ToArray();
            int end = tick + TicksPerBeat * step.Beats;
            switch (session.Rhythm)
            {
                case Rhythm.Block:
                    var spread = session.Instrument == Instrument.Guitar ? 16 : 4;
                    // Re-strike very long acoustic chords on a beat before the recording dies away.
                    int hold = step.Beats;
                    if (session.Instrument is Instrument.Guitar or Instrument.Piano && step.Beats * 60 > 4.5 * session.Bpm)
                        hold = Math.Min(4, session.Bpm / 14);
                    for (int start = tick; start < end; start += hold * TicksPerBeat)
                    {
                        int finish = Math.Min(end, start + hold * TicksPerBeat);
                        for (int i = 0; i < pitches.Length; i++)
                        {
                            int emphasis = i == 0 ? 77 : i == voices.Length ? 92 : 84;
                            notes.Add(new(pitches[i], start + i * spread, finish, start == tick ? emphasis : emphasis - 9));
                        }
                    }
                    break;
                case Rhythm.Arpeggio:
                    // A short step still needs the third, seventh and other defining pitches.
                    // Skip the doubled root of four-note chords and fit a full sweep in the step.
                    if (step.Beats <= 2)
                    {
                        var sweep = voices.Length == 3 ? pitches : [bass, .. voices.Where(p => p % 12 != step.Chord.Root)];
                        for (int i = 0; i < sweep.Length; i++)
                            notes.Add(new(sweep[i], tick + (end - tick) * i / sweep.Length, end, i % 2 == 0 ? 94 : 80));
                        break;
                    }
                    // Walk up and down the chord. The bass rings under the moving upper voices.
                    int[] order = voices.Length == 3 ? [0, 1, 2, 3, 2, 1, 3, 2] : [0, 1, 2, 3, 4, 3, 2, 1];
                    for (int i = 0; i < step.Beats * 2; i++)
                    {
                        int voice = order[i % order.Length];
                        int onset = tick + i * TicksPerBeat / 2;
                        int duration = voice == 0 ? TicksPerBeat * 4 : TicksPerBeat;
                        notes.Add(new(pitches[voice], onset, Math.Min(end, onset + duration), i % 2 == 0 ? 94 : 80));
                    }
                    break;
                case Rhythm.Pulse:
                    for (int i = 0; i < step.Beats; i++)
                    {
                        int onset = tick + i * TicksPerBeat;
                        if (i % 2 == 0) notes.Add(new(bass, onset, onset + 390, 88));
                        for (int v = 0; v < voices.Length; v++)
                        {
                            int offset = i % 2 == 0 ? 240 : 0;
                            notes.Add(new(voices[v], onset + offset + v * 8, onset + offset + 185, i % 2 == 0 ? 73 : 90));
                        }
                    }
                    break;
                default:
                    RhythmPatterns.Play(notes, session, tick, end, bass, voices);
                    break;
            }
            tick = end;
            previous = voices;
        }
        Notes = [.. notes.OrderBy(n => n.Start)];
        StepStarts = [.. starts];
    }

    // Try all inversions near middle C. Keep adjacent chords close and the bass independent.
    private static int[] Voice(Chord chord, int[] previous)
    {
        var pitches = chord.Intervals.ToArray().Select(i => (chord.Root + i) % 12).Order().ToArray();
        int[] best = [];
        int leastMovement = int.MaxValue;
        for (int inversion = 0; inversion < pitches.Length; inversion++)
        {
            var candidate = new int[pitches.Length];
            int lowest = 53;
            int movement = 0;
            for (int i = 0; i < pitches.Length; i++)
            {
                int pitch = pitches[(inversion + i) % pitches.Length];
                int midi = lowest + (pitch + 12 - lowest % 12) % 12;
                candidate[i] = midi;
                lowest = midi + 1;
                int distance = midi - previous[Math.Min(i, previous.Length - 1)];
                movement += distance * distance + Math.Abs(midi - (59 + i * 4));
            }
            if (movement >= leastMovement) continue;
            best = candidate;
            leastMovement = movement;
        }
        return best;
    }

    public int FrameAtTick(int tick) => (int)Math.Round(
        (double)tick * AudioRenderer.Rate * 60 / (TicksPerBeat * Session.Bpm));

    public int StepAtFrame(int frame)
    {
        for (int i = StepStarts.Length - 1; i > 0; i--)
            if (frame >= FrameAtTick(StepStarts[i])) return i;
        return 0;
    }
}
