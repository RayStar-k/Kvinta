using System.Buffers.Binary;
using System.Collections.Concurrent;
using Kvinta.Core.Composition;

namespace Kvinta.Sound;

/// <summary>Streaming 16-bit stereo PCM renderer. Memory use is independent of the duration of a take.</summary>
public sealed class AudioRenderer
{
    public const int Rate = 44100;
    public const int BytesPerFrame = 4;
    public const int BlockFrames = 2048;
    private readonly float[] _left = new float[BlockFrames], _right = new float[BlockFrames];
    private readonly float[] _echoL = new float[1847], _echoR = new float[2371];
    private readonly List<Voice> _active = [];
    private int _next;
    public Arrangement Arrangement { get; }
    public int Position { get; private set; }
    public int Length { get; }

    public AudioRenderer(Arrangement arrangement)
    {
        Arrangement = arrangement;
        Length = arrangement.FrameAtTick(arrangement.Ticks);
    }

    /// <summary>Fill at most one block. Return the number of bytes, or zero at end of stream.</summary>
    public int Read(byte[] destination)
    {
        int count = Math.Min(Math.Min(BlockFrames, destination.Length / BytesPerFrame), Length - Position);
        if (count == 0) return 0;
        Array.Clear(_left, 0, count);
        Array.Clear(_right, 0, count);

        var notes = Arrangement.Notes;
        while (_next < notes.Length && Arrangement.FrameAtTick(notes[_next].Start) < Position + count)
            _active.Add(new Voice(Arrangement, notes[_next++]));
        for (int v = _active.Count - 1; v >= 0; v--)
        {
            var voice = _active[v];
            voice.Mix(Position, count, _left, _right);
            if (voice.End <= Position + count) _active.RemoveAt(v);
        }

        for (int i = 0; i < count; i++)
        {
            int frame = Position + i;
            // Short, cross-fed reflections keep the centre clear and add some width.
            int a = frame % _echoL.Length;
            int b = frame % _echoR.Length;
            float left = _left[i] + _echoR[b] * .18f;
            float right = _right[i] + _echoL[a] * .18f;
            _echoL[a] = left;
            _echoR[b] = right;
            float fade = Math.Min(1f, (Length - frame - 1) / (Rate * .055f));
            var output = destination.AsSpan(i * BytesPerFrame);
            BinaryPrimitives.WriteInt16LittleEndian(output, Limit(left * fade));
            BinaryPrimitives.WriteInt16LittleEndian(output[2..], Limit(right * fade));
        }
        Position += count;
        return count * BytesPerFrame;
    }

    private static short Limit(float value) => (short)(MathF.Tanh(value) * 31700);

    private sealed class Voice
    {
        private readonly int _start, _release;
        private readonly Instrument _instrument;
        private readonly short[]? _sample;
        private readonly double _speed;
        private readonly float _gainL, _gainR;
        public int End { get; }

        public Voice(Arrangement arrangement, Note note)
        {
            _instrument = arrangement.Session.Instrument;
            _start = arrangement.FrameAtTick(note.Start);
            _release = arrangement.FrameAtTick(note.End);
            End = _release + (int)(Rate * (_instrument == Instrument.Pad ? .4 : .14));
            if (_instrument is Instrument.Piano or Instrument.Guitar)
            {
                int first = _instrument == Instrument.Piano ? 36 : 40;
                int source = first + Math.Clamp((note.Midi - first + 1) / 3, 0, _instrument == Instrument.Piano ? 15 : 14) * 3;
                _sample = Samples.GetOrAdd((_instrument, source), ReadSample);
                _speed = 32000.0 / Rate * Math.Pow(2, (note.Midi - source) / 12.0);
            }
            else
                _speed = Math.Tau * 440.0 * Math.Pow(2, (note.Midi - 69) / 12.0) / Rate;
            float pan = Math.Clamp((note.Midi - 60) * .012f, -.21f, .21f);
            float gain = note.Velocity / 127f * .77f;
            _gainL = gain * (1 - pan);
            _gainR = gain * (1 + pan);
        }

        public void Mix(int frame, int count, float[] left, float[] right)
        {
            int limit = Math.Min(End - frame, count);
            for (int i = Math.Max(0, _start - frame); i < limit; i++)
            {
                int age = frame + i - _start;
                double phase = age * _speed;
                float value;
                if (_sample != null)
                {
                    int j = (int)phase;
                    if (j + 1 >= _sample.Length) break;
                    value = (_sample[j] + (_sample[j + 1] - _sample[j]) * (float)(phase - j)) / 32768f;
                }
                else
                {
                    float t = (float)age / Rate;
                    value = _instrument == Instrument.Electric ? Electric(phase, t) : Pad(phase, t);
                }
                if (frame + i > _release)
                {
                    float release = (float)(End - frame - i) / (End - _release);
                    value *= release * release;
                }
                left[i] += value * _gainL;
                right[i] += value * _gainR;
            }
        }

        private static float Electric(double phase, float t)
        {
            double mod = Math.Sin(phase * 2.003) * (1.3 * Math.Exp(-5 * t) + .13);
            double tremolo = .91 + .09 * Math.Sin(Math.Tau * 4.7 * t);
            return (float)(.36 * Math.Sin(phase + mod) * tremolo * Math.Exp(-.99 * t) * Math.Min(1, t * 280));
        }

        private static float Pad(double phase, float t)
        {
            double envelope = Math.Min(1, t / .14) * (.92 + .08 * Math.Cos(Math.Tau * .6 * t));
            return (float)((.14 * Math.Sin(phase) + .088 * Math.Sin(phase * .996)
                + .088 * Math.Sin(phase * 1.004) + .052 * Math.Sin(phase * 2.002)
                + .028 * Math.Sin(phase * 2.998)) * envelope);
        }
    }

    private static readonly ConcurrentDictionary<(Instrument, int), short[]> Samples = new();

    private static short[] ReadSample((Instrument Instrument, int Midi) id)
    {
        var path = $"Kvinta.Sound.Samples.{id.Instrument}.{id.Midi}.pcm";
        using var stream = typeof(AudioRenderer).Assembly.GetManifestResourceStream(path)
            ?? throw new InvalidDataException($"В сборке отсутствует запись {id.Instrument} {id.Midi}.");
        var data = new short[stream.Length / 2];
        stream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(data.AsSpan()));
        if (!BitConverter.IsLittleEndian) BinaryPrimitives.ReverseEndianness(data, data);
        return data;
    }
}
