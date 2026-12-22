using System.Collections.Immutable;

namespace Kvinta.Core.Theory;

public readonly record struct MusicalKey
{
    public int Root { get; }
    public bool Minor { get; }
    public Chord Tonic => new(Root, Minor ? ChordKind.Minor : ChordKind.Major);
    public string RootName => Pitch.Name(Root, Minor);
    public string Name => Pitch.Solfege(RootName) + (Minor ? " минор" : " мажор");
    public MusicalKey Relative => new(Root + (Minor ? 3 : -3), !Minor);
    public int Signature
    {
        get
        {
            int fifths = (Minor ? Relative.Root : Root) * 7 % 12;
            return fifths > 6 ? fifths - 12 : fifths;
        }
    }
    public MusicalKey Transpose(int semitones) => new(Root + semitones % 12, Minor);

    public MusicalKey(int root, bool minor = false)
    {
        Root = Pitch.Mod12(root);
        Minor = minor;
    }

    public static ImmutableArray<MusicalKey> Circle { get; } =
        Enumerable.Range(0, 12).Select(i => new MusicalKey(7 * i)).ToImmutableArray();

    public static MusicalKey Parse(string? text)
    {
        var chord = Chord.Parse(text);
        if (chord.Kind is not (ChordKind.Major or ChordKind.Minor))
            throw new FormatException("Для тональности укажите мажор или минор, например D или Bm.");
        return new(chord.Root, chord.Kind == ChordKind.Minor);
    }

    public override string ToString() => Tonic.ToString();

    private ReadOnlySpan<int> Scale => Minor ? [0, 2, 3, 5, 7, 8, 10] : [0, 2, 4, 5, 7, 9, 11];

    /// <summary>Scale degrees are numbered 1 through 7 in the natural major or minor scale.</summary>
    public Chord At(int degree, bool seventh = false)
    {
        if (degree is < 1 or > 7) throw new ArgumentOutOfRangeException(nameof(degree));
        int i = degree - 1;
        int majorIndex = Minor ? (i + 5) % 7 : i;
        var kind = (majorIndex, seventh) switch
        {
            (0 or 3, true) => ChordKind.Major7,
            (4, true) => ChordKind.Dominant7,
            (6, true) => ChordKind.HalfDiminished,
            (_, true) => ChordKind.Minor7,
            (0 or 3 or 4, false) => ChordKind.Major,
            (6, false) => ChordKind.Diminished,
            _ => ChordKind.Minor
        };
        return new Chord(Root + Scale[i], kind);
    }

    public bool Contains(Chord chord)
    {
        foreach (var interval in chord.Intervals)
            if (!Scale.Contains(Pitch.Mod12(chord.Root + interval - Root))) return false;
        return true;
    }

    // Keep staff spelling and Roman numerals consistent for notes outside the natural scale.
    private (int Index, string Accidental) ScalePosition(Chord chord)
    {
        int position = Pitch.Mod12(chord.Root - Root);
        int index = Scale.IndexOf(position);
        if (index >= 0) return (index, "");
        int lower = Scale.IndexOf(position - 1);
        int upper = Scale.IndexOf((position + 1) % 12);
        // Diminished leading chords resolve upwards. A double sharp is possible in D# minor.
        bool raise = chord.Triad.Kind == ChordKind.Diminished;
        var usual = Pitch.Name(chord.Root, chord.Triad.Kind == ChordKind.Minor);
        int letter = (Pitch.LetterIndex(RootName[0]) + lower) % 7;
        return raise || Pitch.LetterIndex(usual[0]) == letter ? (lower, "♯") : (upper, "♭");
    }

    public string Degree(Chord chord)
    {
        var (index, prefix) = ScalePosition(chord);
        string[] numerals = ["I", "II", "III", "IV", "V", "VI", "VII"];
        var numeral = numerals[index];
        if (chord.Triad.Kind is ChordKind.Minor or ChordKind.Diminished)
            numeral = numeral.ToLowerInvariant();
        string suffix = chord.Kind switch
        {
            ChordKind.Major or ChordKind.Minor => "",
            ChordKind.Minor7 => "7",
            ChordKind.Diminished => "°",
            ChordKind.HalfDiminished => "ø7",
            ChordKind.Diminished7 => "°7",
            ChordKind.Augmented => "+",
            _ => chord.Suffix
        };
        return prefix + numeral + suffix;
    }

    private string SpellRoot(Chord chord)
    {
        int degree = ScalePosition(chord).Index;
        return Pitch.Spell(chord.Root, Pitch.LetterIndex(RootName[0]) + degree);
    }

    public string Symbol(Chord chord) => SpellRoot(chord) + chord.Suffix;

    public string[] Notes(Chord chord, bool solfege = false)
    {
        int letter = Pitch.LetterIndex(SpellRoot(chord)[0]);
        var intervals = chord.Intervals;
        var notes = new string[intervals.Length];
        for (int i = 0; i < intervals.Length; i++)
        {
            int steps = (chord.Kind, i) switch
            {
                (ChordKind.Sus2, 1) => 1,
                (ChordKind.Sus4, 1) => 3,
                (ChordKind.Add9, 3) => 8,
                _ => i * 2
            };
            var note = Pitch.Spell(chord.Root + intervals[i], letter + steps);
            notes[i] = solfege ? Pitch.Solfege(note) : note;
        }
        return notes;
    }

    public static MusicalKey Estimate(IReadOnlyList<Chord> chords)
    {
        if (chords.Count == 0) return default;
        return Circle.SelectMany(key => new[] { key, key.Relative }).MaxBy(key =>
        {
            int score = 0;
            foreach (var chord in chords)
            {
                if (key.Contains(chord)) score += 5;
                else if (chord.Triad == new Chord(key.Root + 7)) score += 4;
                if (chord.Triad == key.Tonic) score++;
            }
            if (chords[0].Triad == key.Tonic) score += 3;
            if (chords[^1].Triad == key.Tonic) score += 2;
            if (chords.Count >= 2 && chords[^2].Triad == new Chord(key.Root + 7) &&
                chords[^1].Triad == key.Tonic) score += 4;
            return score;
        });
    }
}
