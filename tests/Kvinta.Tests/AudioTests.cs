using System.Buffers.Binary;
using System.Security.Cryptography;
using Kvinta.Core.Composition;
using Kvinta.Core.Theory;
using Kvinta.Sound;

namespace Kvinta.Tests;

public class AudioTests
{
    [Fact]
    public void RendersAllInstrumentsAndRhythmsAsDistinctNonSilentStereo()
    {
        var fingerprints = new HashSet<string>();
        foreach (var instrument in Enum.GetValues<Instrument>())
            foreach (var rhythm in Enum.GetValues<Rhythm>())
            {
                var session = Session.Parse("C:1 F#m7:1") with { Instrument = instrument, Bpm = 120, Rhythm = rhythm };
                using var stream = new MemoryStream();
                WaveWriter.Write(stream, session);
                var bytes = stream.ToArray();
                Assert.True(fingerprints.Add(Convert.ToHexString(SHA256.HashData(bytes))));
                Assert.Equal(44 + 44100 * 4, bytes.Length);
                Assert.True(bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8));
                Assert.True(bytes.AsSpan(8, 8).SequenceEqual("WAVEfmt "u8));
                Assert.Equal(bytes.Length - 8, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4)));
                Assert.Equal(2, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(22)));
                Assert.Equal(44100, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(24)));
                Assert.Equal(16, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(34)));
                Assert.Equal(bytes.Length - 44, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(40)));
                long energy = 0;
                long difference = 0;
                for (int i = 44; i < bytes.Length; i += 4)
                {
                    int left = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i));
                    int right = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i + 2));
                    energy += left * left;
                    difference += Math.Abs(right - left);
                }
                Assert.InRange(Math.Sqrt(energy / 44100.0), 400, 18000);
                Assert.True(difference > 44100);
                Assert.Equal(0, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 4)));
            }
    }

    [Fact]
    public void StrumsHaveTheExpectedPositionsAndAlternateStrokeDirection()
    {
        void Check(Rhythm rhythm, int[] sixteenths, string strokes)
        {
            var session = Session.Parse("C") with { Rhythm = rhythm, Instrument = Instrument.Guitar };
            var plan = new Arrangement(session);
            var groups = plan.Notes.GroupBy(n => n.Start / 120).ToArray();
            Assert.Equal(sixteenths, groups.Select(g => g.Key));
            for (int i = 0; i < groups.Length; i++)
            {
                var hits = groups[i].Select(n => n.Midi).ToArray();
                Assert.Equal(sixteenths[i] * 120, groups[i].First().Start);
                Assert.Equal(strokes[i] == 'D' ? hits.Order() : hits.OrderDescending(), hits);
            }
        }

        Check(Rhythm.Strum6, [0, 4, 6, 10, 12, 14], "DDUUDU");
        Check(Rhythm.Strum8, [0, 3, 4, 6, 9, 10, 12, 15], "DUDUUDDU");
    }

    [Fact]
    public void PatternsHaveDistinctAccentsAndKeepTheirPhaseAcrossChordChanges()
    {
        int[] Starts(Rhythm rhythm, bool bass, string phrase = "C") =>
            new Arrangement(Session.Parse(phrase) with { Rhythm = rhythm }).Notes
                .Where(n => n.Midi < 53 == bass).Select(n => n.Start).ToArray();

        Assert.Equal([0, 960], Starts(Rhythm.Reggae, true));
        Assert.Equal([240, 720, 1200, 1680], Starts(Rhythm.Reggae, false).Chunk(3).Select(c => c[0]));
        Assert.Equal([0, 720, 960, 1680], Starts(Rhythm.Bossa, true));
        Assert.Equal([0, 720, 1440], Starts(Rhythm.Bossa, false).Chunk(3).Select(c => c[0]));
        Assert.Equal(Enumerable.Range(0, 12).Select(i => i * 160), Starts(Rhythm.Triplets, false));
        Assert.Equal([0, 1440], Starts(Rhythm.Waltz, true, "C:2 Am:2 G:2"));
        Assert.Equal([480, 960, 1920, 2400], Starts(Rhythm.Waltz, false, "C:2 Am:2 G:2").Chunk(3).Select(c => c[0]));
        var shuffle = new Arrangement(Session.Parse("C:2") with { Rhythm = Rhythm.Shuffle });
        Assert.Equal([0, 320, 480, 800], shuffle.Notes.Select(n => n.Start / 80 * 80).Distinct());
    }

    [Fact]
    public void AllRhythmsPreserveShortAndIrregularChordsWithoutOverlappingNotes()
    {
        var steps = Enum.GetValues<ChordKind>().SelectMany((kind, root) =>
            new[] { 1, 4, 2, 1, 3, 8, 1, 1 }.Select(beats => new Step(new Chord(root, kind), beats)));
        foreach (var group in steps.Chunk(Session.MaxSteps))
            foreach (var rhythm in Enum.GetValues<Rhythm>())
                foreach (var instrument in new[] { Instrument.Guitar, Instrument.Piano })
                {
                    var plan = new Arrangement(new Session(default, [.. group], 0, 220, instrument, rhythm));
                    var ends = new int[128];
                    for (int i = 0; i < group.Length; i++)
                    {
                        var step = group[i];
                        int start = plan.StepStarts[i];
                        int end = start + step.Beats * Arrangement.TicksPerBeat;
                        var notes = plan.Notes.Where(n => n.Start >= start && n.Start < end).ToArray();
                        var tones = step.Chord.Intervals.ToArray().Select(p => (p + step.Chord.Root) % 12).Order();
                        Assert.Equal(tones, notes.Select(n => n.Midi % 12).Distinct().Order());
                        foreach (var note in notes)
                        {
                            Assert.InRange(note.End, note.Start + 1, end);
                            Assert.InRange(note.Velocity, 1, 127);
                            Assert.True(note.Start >= ends[note.Midi], $"{rhythm}, {step}, {note}");
                            ends[note.Midi] = note.End;
                        }
                    }
                }
    }

    [Fact]
    public void MidiTimeSignatureMatchesTheChosenMeter()
    {
        foreach (var rhythm in Enum.GetValues<Rhythm>())
        {
            using var stream = new MemoryStream();
            MidiWriter.Write(stream, Session.Parse("Am:3 E7:3") with { Rhythm = rhythm });
            byte beats = rhythm == Rhythm.Waltz ? (byte)3 : (byte)4;
            Assert.True(stream.ToArray().AsSpan(29, 8).SequenceEqual(new byte[] { 0, 255, 88, 4, beats, 2, 24, 8 }));
        }
    }

    [Fact]
    public void ShortArpeggiosRetainEveryChordTone()
    {
        foreach (var kind in Enum.GetValues<ChordKind>())
            for (int root = 0; root < 12; root++)
                for (int beats = 1; beats <= 2; beats++)
                {
                    var chord = new Chord(root, kind);
                    var plan = new Arrangement(new Session(default, [new Step(chord, beats)], 0, Rhythm: Rhythm.Arpeggio));
                    var expected = chord.Intervals.ToArray().Select(i => (root + i) % 12).Order();
                    Assert.Equal(expected, plan.Notes.Select(n => n.Midi % 12).Distinct().Order());
                    Assert.Equal(4, plan.Notes.Select(n => n.Start).Distinct().Count());
                    Assert.All(plan.Notes, n => Assert.InRange(n.End, n.Start + 1, plan.Ticks));
                }
    }

    [Fact]
    public void LongSlowAcousticChordsKeepPlayingUntilTheLastBeat()
    {
        foreach (var instrument in new[] { Instrument.Piano, Instrument.Guitar })
        {
            var session = Session.Parse("C:8") with { Instrument = instrument, Bpm = 40 };
            var plan = new Arrangement(session);
            Assert.All(plan.Notes, n => Assert.InRange(n.End - n.Start, 1, 2 * Arrangement.TicksPerBeat));
            Assert.Equal(plan.Ticks, plan.Notes.Max(n => n.End));
            using var stream = new MemoryStream();
            WaveWriter.Write(stream, session);
            var samples = stream.ToArray();
            int lastBeat = (int)(session.Duration.TotalSeconds - 1.5) * AudioRenderer.Rate * 4 + 44;
            Assert.True(samples.AsSpan(lastBeat).ContainsAnyExcept((byte)0));
        }
    }

    [Fact]
    public void SteadyChordsContainTheirExpectedFundamentalFrequencies()
    {
        foreach (var instrument in Enum.GetValues<Instrument>())
        {
            using var stream = new MemoryStream();
            WaveWriter.Write(stream, Session.Parse("C:2") with { Instrument = instrument, Bpm = 120 });
            var pcm = stream.ToArray().AsSpan(44).ToArray();
            double Energy(double frequency)
            {
                double x = 0, y = 0;
                for (int i = 0; i < 22050; i++)
                {
                    double sample = BinaryPrimitives.ReadInt16LittleEndian(pcm.AsSpan((i + 2500) * 4));
                    double phase = Math.Tau * frequency * i / 44100;
                    x += Math.Cos(phase) * sample;
                    y += Math.Sin(phase) * sample;
                }
                return x * x + y * y;
            }
            foreach (double f in new[] { 261.63, 329.63, 392.0 })
                Assert.True(Energy(f) > Energy(f * 1.06) * 3, $"Ожидалась частота {f} Гц для {instrument}");
        }
    }

    [Fact]
    public void NotesAndDurationsAgreeWithScoreAcrossAllPresetsAndTranspositions()
    {
        foreach (var preset in Presets.All)
            foreach (var rhythm in Enum.GetValues<Rhythm>())
                for (int shift = 0; shift < 12; shift++)
                {
                    var session = preset.Session.Transpose(shift) with { Rhythm = rhythm };
                    var plan = new Arrangement(session);
                    Assert.Equal(session.TotalBeats * Arrangement.TicksPerBeat, plan.Ticks);
                    Assert.Equal((int)Math.Round(session.Duration.TotalSeconds * AudioRenderer.Rate), plan.FrameAtTick(plan.Ticks));
                    for (int i = 0; i < session.Steps.Length; i++)
                        Assert.Equal(i, plan.StepAtFrame(plan.FrameAtTick(plan.StepStarts[i])));
                    var alreadyPlaying = new int[128];
                    foreach (var note in plan.Notes)
                    {
                        var step = session.Steps[plan.StepAtFrame(plan.FrameAtTick(note.Start))];
                        var pitch = (note.Midi - step.Chord.Root + 12) % 12;
                        Assert.Contains(pitch, step.Chord.Intervals.ToArray().Select(n => n % 12));
                        Assert.InRange(note.Midi, 36, 82);
                        Assert.InRange(note.End, note.Start + 1, plan.Ticks);
                        Assert.True(note.Start >= alreadyPlaying[note.Midi]);
                        alreadyPlaying[note.Midi] = note.End;
                    }
                }
    }

    [Fact]
    public void StandardMidiHeaderCarriesTempoAndInstrumentAndTrackHasAnEndMarker()
    {
        using var stream = new MemoryStream();
        MidiWriter.Write(stream, Session.Parse("F#m7:2 B7:2 Emaj7") with { Bpm = 120, Instrument = Instrument.Guitar });
        var bytes = stream.ToArray();
        Assert.True(bytes.AsSpan(0, 4).SequenceEqual("MThd"u8));
        Assert.Equal(480, BinaryPrimitives.ReadInt16BigEndian(bytes.AsSpan(12)));
        Assert.True(bytes.AsSpan(14, 4).SequenceEqual("MTrk"u8));
        Assert.Equal(bytes.Length - 22, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(18)));
        Assert.True(bytes.AsSpan(22, 7).SequenceEqual(new byte[] { 0, 255, 81, 3, 7, 161, 32 }));
        Assert.True(bytes.AsSpan().IndexOf(new byte[] { 0, 192, 24 }) > 0);
        Assert.True(bytes.AsSpan(^3).SequenceEqual(new byte[] { 255, 47, 0 }));
    }

    [Fact]
    public void PlaybackFollowsConsumedFramesAndPausesLoopsAndStops()
    {
        var device = new MemoryOutput();
        using var player = new Playback(device);
        var session = Session.Parse("Am:1 E:1") with { Bpm = 120 };
        player.Start(session, 65);
        Assert.Equal(65, device.Volume);
        Assert.Equal(0, player.Step);
        Assert.False(device.Paused);
        Assert.InRange(device.QueuedBytes, AudioRenderer.Rate * 4 / 5, AudioRenderer.Rate);
        void Consume(int chunks)
        {
            for (int i = 0; i < chunks; i++)
            {
                device.Consume(4410);
                player.Pump();
            }
        }
        Consume(5);
        Assert.Equal(1, player.Step);
        Assert.Equal(.5, player.Progress, 4);
        player.TogglePause();
        Assert.True(device.Paused);
        Consume(3);
        Assert.Equal(.5, player.Progress, 4);
        player.TogglePause();
        Consume(5);
        Assert.Equal(PlaybackState.Stopped, player.State);
        Assert.Equal(-1, player.Step);
        player.Start(session with { Loop = true }, 50);
        Consume(12);
        Assert.Equal(0, player.Step);
        Assert.Equal(.2, player.Progress, 4);
        player.Stop();
        Assert.Equal(0, device.QueuedBytes);
        Assert.True(device.Paused);
    }

    [Fact]
    public void EmptyAndCancelledExportsAreRejected()
    {
        Assert.Throws<InvalidOperationException>(() => new Arrangement(Session.Empty));
        Assert.Throws<OperationCanceledException>(() => WaveWriter.Write(Stream.Null, Session.Parse("C"), new CancellationToken(true)));
    }
}

internal sealed class MemoryOutput : IAudioOutput
{
    public int QueuedBytes { get; private set; }
    public int Volume { get; private set; }
    public bool Paused { get; private set; } = true;
    public void Open() { }
    public void Queue(byte[] data, int length) => QueuedBytes += length;
    public void SetVolume(int percent) => Volume = percent;
    public void Flush() { }
    public void SetPaused(bool paused) => Paused = paused;
    public void Consume(int frames)
    {
        if (!Paused) QueuedBytes = Math.Max(0, QueuedBytes - frames * AudioRenderer.BytesPerFrame);
    }
    public void Clear() { QueuedBytes = 0; Paused = true; }
    public void Dispose() => Clear();
}
