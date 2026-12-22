namespace Kvinta.Core.Theory;

public enum ChordKind
{
    Major, Minor, Dominant7, Major7, Minor7, Diminished, HalfDiminished, Diminished7,
    Sus2, Sus4, Add9, Augmented
}

/// <summary>A pitch class (C = 0) and chord quality, independent of spelling and voicing.</summary>
public readonly record struct Chord
{
    public int Root { get; }
    public ChordKind Kind { get; }

    public Chord(int root, ChordKind kind = ChordKind.Major)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        Root = Pitch.Mod12(root);
        Kind = kind;
    }

    public ReadOnlySpan<int> Intervals => Kind switch
    {
        ChordKind.Major => [0, 4, 7],
        ChordKind.Minor => [0, 3, 7],
        ChordKind.Dominant7 => [0, 4, 7, 10],
        ChordKind.Major7 => [0, 4, 7, 11],
        ChordKind.Minor7 => [0, 3, 7, 10],
        ChordKind.Diminished => [0, 3, 6],
        ChordKind.HalfDiminished => [0, 3, 6, 10],
        ChordKind.Diminished7 => [0, 3, 6, 9],
        ChordKind.Sus2 => [0, 2, 7],
        ChordKind.Sus4 => [0, 5, 7],
        ChordKind.Add9 => [0, 4, 7, 14],
        ChordKind.Augmented => [0, 4, 8],
        _ => throw new InvalidOperationException()
    };

    public string Suffix => Kind switch
    {
        ChordKind.Major => "",
        ChordKind.Minor => "m",
        ChordKind.Dominant7 => "7",
        ChordKind.Major7 => "maj7",
        ChordKind.Minor7 => "m7",
        ChordKind.Diminished => "dim",
        ChordKind.HalfDiminished => "m7b5",
        ChordKind.Diminished7 => "dim7",
        ChordKind.Sus2 => "sus2",
        ChordKind.Sus4 => "sus4",
        ChordKind.Add9 => "add9",
        ChordKind.Augmented => "aug",
        _ => throw new InvalidOperationException()
    };

    public string Description => Kind switch
    {
        ChordKind.Major => "Мажор",
        ChordKind.Minor => "Минор",
        ChordKind.Dominant7 => "Доминантсептаккорд",
        ChordKind.Major7 => "Большой мажорный септаккорд",
        ChordKind.Minor7 => "Малый минорный септаккорд",
        ChordKind.Diminished => "Уменьшённое трезвучие",
        ChordKind.HalfDiminished => "Полууменьшённый септаккорд",
        ChordKind.Diminished7 => "Уменьшённый септаккорд",
        ChordKind.Sus2 => "С задержанием на секунду",
        ChordKind.Sus4 => "С задержанием на кварту",
        ChordKind.Add9 => "Мажор с ноной",
        ChordKind.Augmented => "Увеличенное трезвучие",
        _ => throw new InvalidOperationException()
    };

    public Chord Triad => Kind switch
    {
        ChordKind.Dominant7 or ChordKind.Major7 or ChordKind.Add9 => new(Root),
        ChordKind.Minor7 => new(Root, ChordKind.Minor),
        ChordKind.HalfDiminished or ChordKind.Diminished7 => new(Root, ChordKind.Diminished),
        _ => this
    };

    public Chord Transpose(int semitones) => new(Root + semitones % 12, Kind);

    public static Chord Parse(string? token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        var symbol = token.Trim().Replace('♯', '#').Replace('♭', 'b');
        int letter = Pitch.LetterIndex(symbol[0]);
        if (letter < 0) throw InvalidChord(token);
        int accidental = symbol.Length < 2 ? 0 : symbol[1] switch { '#' => 1, 'b' => -1, _ => 0 };
        if (accidental != 0 && symbol.Length >= 3 && symbol[2] == symbol[1]) accidental *= 2;
        var suffix = symbol[(1 + Math.Abs(accidental))..];
        var kind = suffix switch
        {
            "" or "maj" or "M" => ChordKind.Major,
            "m" or "min" => ChordKind.Minor,
            "7" => ChordKind.Dominant7,
            "maj7" or "M7" => ChordKind.Major7,
            "m7" or "min7" => ChordKind.Minor7,
            "dim" or "°" => ChordKind.Diminished,
            "m7b5" or "ø7" or "ø" => ChordKind.HalfDiminished,
            "dim7" or "°7" => ChordKind.Diminished7,
            "sus2" => ChordKind.Sus2,
            "sus4" or "sus" => ChordKind.Sus4,
            "add9" => ChordKind.Add9,
            "aug" or "+" => ChordKind.Augmented,
            _ => throw InvalidChord(token)
        };
        return new(Pitch.Natural(letter) + accidental, kind);
    }

    private static FormatException InvalidChord(string token) =>
        new($"Неизвестный аккорд «{token}». Примеры записи — C, F#m, Bbmaj7, G7.");

    public override string ToString() => Pitch.Name(Root, Triad.Kind == ChordKind.Minor) + Suffix;
}

internal static class Pitch
{
    private const string Letters = "CDEFGAB";
    private static readonly string[] MajorNames = ["C", "Db", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B"];
    private static readonly string[] MinorNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "Bb", "B"];
    private static readonly string[] Syllables = ["До", "Ре", "Ми", "Фа", "Соль", "Ля", "Си"];

    internal static int Mod12(int n) => (n % 12 + 12) % 12;
    internal static int Natural(int i) => ((ReadOnlySpan<int>)[0, 2, 4, 5, 7, 9, 11])[i];
    internal static int LetterIndex(char c) => Letters.IndexOf(char.ToUpperInvariant(c));
    internal static string Name(int root, bool minor) => (minor ? MinorNames : MajorNames)[root];
    internal static string Solfege(string name) => Syllables[LetterIndex(name[0])] + name[1..];

    // The third of F# is A#, never Bb. Keep the letter dictated by the interval.
    internal static string Spell(int root, int letter)
    {
        letter %= 7;
        int offset = Mod12(root - Natural(letter) + 6) - 6;
        return Letters[letter] + new string(offset < 0 ? 'b' : '#', Math.Abs(offset));
    }
}
