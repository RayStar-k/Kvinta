using System.Collections.Immutable;
using System.Globalization;
using Kvinta.Core.Theory;

namespace Kvinta.Core.Composition;

public enum Instrument { Piano, Guitar, Electric, Pad }

public readonly record struct Step(Chord Chord, int Beats = 4)
{
    public const int MaxBeats = 8;

    public static Step Parse(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        int colon = value.IndexOf(':');
        if (colon < 0) return new(Chord.Parse(value));
        if (!int.TryParse(value.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int beats)
            || beats is < 1 or > MaxBeats)
            throw new FormatException($"Укажите от 1 до {MaxBeats} долей, например Am:2.");
        return new(Chord.Parse(value[..colon]), beats);
    }

    public string Format(MusicalKey key) => key.Symbol(Chord) + (Beats == 4 ? "" : $":{Beats}");
}

/// <summary>Immutable document shared by the desktop, command line and audio renderer.</summary>
public sealed record Session(MusicalKey Key, ImmutableArray<Step> Steps, int Selected = -1,
    int Bpm = 96, Instrument Instrument = Instrument.Piano, Rhythm Rhythm = Rhythm.Block, bool Loop = false)
{
    public const int MaxSteps = 32;
    public const int MinBpm = 40;
    public const int MaxBpm = 220;
    public static Session Empty { get; } = new(default, []);
    public int TotalBeats => Steps.Sum(step => step.Beats);
    public TimeSpan Duration => TimeSpan.FromSeconds(60.0 * TotalBeats / Bpm);
    public string Sequence => string.Join(' ', Steps.Select(s => s.Format(Key)));

    internal Session Append(Chord chord, int? beats = null) => this with
    {
        Steps = Steps.Add(new Step(chord, beats ?? Rhythm.BeatsPerBar())),
        Selected = Steps.Length
    };

    public static Session Parse(string sequence, MusicalKey? key = null)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        var parts = sequence.Split([' ', '\t', '\n', '\r', ',', '|', ';', '—', '–', '-'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) throw new FormatException("Введите аккорды через пробел, например C G Am F.");
        var steps = parts.Select(Step.Parse).ToImmutableArray();
        return new Session(key ?? MusicalKey.Estimate(steps.Select(s => s.Chord).ToArray()), steps, 0).Validate();
    }

    public Session Validate()
    {
        if (Steps.IsDefault || Steps.Length > MaxSteps)
            throw new FormatException($"В последовательности может быть до {MaxSteps} аккордов.");
        if (Steps.Any(s => s.Beats is < 1 or > Step.MaxBeats))
            throw new FormatException($"Длительность аккорда должна быть от 1 до {Step.MaxBeats} долей.");
        if (Selected < (Steps.IsEmpty ? -1 : 0) || Selected >= Steps.Length)
            throw new FormatException("Выбранный аккорд отсутствует в последовательности.");
        if (Bpm is < MinBpm or > MaxBpm)
            throw new FormatException($"Темп должен быть от {MinBpm} до {MaxBpm} BPM.");
        if (!Enum.IsDefined(Instrument) || !Enum.IsDefined(Rhythm))
            throw new FormatException("Неизвестный инструмент или ритм.");
        return this;
    }

    public Session Transpose(int semitones) => semitones % 12 == 0 ? this : this with
    {
        Key = Key.Transpose(semitones),
        Steps = Steps.Select(s => s with { Chord = s.Chord.Transpose(semitones) }).ToImmutableArray()
    };
}
