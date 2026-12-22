using System.Collections.Immutable;
using System.Text.Json;
using Kvinta.Core.Composition;
using Kvinta.Core.Theory;

namespace Kvinta.Core.Catalog;

public sealed record Song(string Title, string Artist, string Part, Uri Source, Session Example)
{
    public string Chords => string.Join("  ", Example.Steps.Select(s => Example.Key.Symbol(s.Chord)));
}

public enum MatchKind { Exact, Transposed, Triads, Fragment }

public sealed record SongMatch(Song Song, MatchKind Kind, int Shift, int EditorStart, int SongStart, int Count,
    bool Reduced)
{
    public string Description
    {
        get
        {
            var labels = new List<string>();
            if (Kind == MatchKind.Fragment)
                labels.Add(EditorStart > 0 || Count == Song.Example.Steps.Length
                    ? $"Шаги {EditorStart + 1}–{EditorStart + Count}"
                    : $"В песне {SongStart + 1}–{SongStart + Count}");
            if (Reduced) labels.Add("По трезвучиям");
            if (Shift != 0)
            {
                var unit = Math.Abs(Shift) switch { 1 => "полутон", <= 4 => "полутона", _ => "полутонов" };
                labels.Add($"{Shift:+0;-0} {unit}");
            }
            return labels.Count == 0 ? "Те же аккорды" : string.Join(" · ", labels);
        }
    }
}

public static class SongCatalog
{
    private sealed record Example(string Title, string Artist, string Part, string Key, string Sequence);
    private sealed record SourceGroup(Uri Source, Example[] Examples);

    public static ImmutableArray<Song> All { get; } = Load();

    /// <summary>Search names and symbols, accepting typographic apostrophes, accidentals and chord separators.</summary>
    public static IEnumerable<Song> Search(string? text, IEnumerable<Song>? songs = null)
    {
        static string Normalize(string value) => string.Join(' ', value.ToLowerInvariant()
            .Replace('ё', 'е').Replace('’', '\'').Replace('♯', '#').Replace('♭', 'b')
            .Split([' ', '\n', '\r', '\t', '-', '—', '–', '|', ','], StringSplitOptions.RemoveEmptyEntries));
        string query = Normalize(text ?? "");
        var source = songs ?? All;
        if (query.Length == 0) return source;
        return source.Where(song => Normalize($"{song.Artist} {song.Title} {song.Chords}")
            .Contains(query, StringComparison.Ordinal));
    }

    private static ImmutableArray<Song> Load()
    {
        using var stream = typeof(SongCatalog).Assembly.GetManifestResourceStream("Kvinta.Core.Catalog.songs.json")!;
        var groups = JsonSerializer.Deserialize<SourceGroup[]>(stream)!;
        return [.. groups.SelectMany(group => group.Examples.Select(t => new Song(t.Title, t.Artist, t.Part,
            group.Source, Session.Parse(t.Sequence, MusicalKey.Parse(t.Key)))))];
    }

    /// <summary>Compare contiguous chords in order. Durations and voicings are deliberately ignored.</summary>
    public static IReadOnlyList<SongMatch> Find(Session session)
    {
        if (session.Steps.Length < 2) return [];
        return All.Select(song => Match(session.Steps, song))
            .OfType<SongMatch>().OrderBy(m => m.Kind).ThenByDescending(m => m.Count)
            .ThenBy(m => m.Reduced).ThenBy(m => Math.Abs(m.Shift)).ToArray();
    }

    private static SongMatch? Match(ImmutableArray<Step> steps, Song song)
    {
        var other = song.Example.Steps;
        int length = Math.Min(steps.Length, other.Length);
        bool fragment = steps.Length != other.Length;
        if (fragment && length < 3) return null;
        SongMatch? best = null;
        // A fragment must cover the entire shorter pattern. Never rotate it or reorder notes.
        for (int offset = 0; offset <= Math.Abs(steps.Length - other.Length); offset++)
        {
            int i = steps.Length > length ? offset : 0;
            int j = other.Length > length ? offset : 0;
            int shift = Pitch.Mod12(other[j].Chord.Root - steps[i].Chord.Root);
            if (shift > 6) shift -= 12;
            bool reduced = false, fits = true;
            for (int k = 0; k < length; k++)
            {
                var a = steps[i + k].Chord.Transpose(shift);
                var b = other[j + k].Chord;
                if (a == b) continue;
                if (a.Triad != b.Triad) { fits = false; break; }
                reduced = true;
            }
            if (!fits) continue;
            var kind = fragment ? MatchKind.Fragment : reduced ? MatchKind.Triads :
                shift == 0 ? MatchKind.Exact : MatchKind.Transposed;
            var match = new SongMatch(song, kind, shift, i, j, length, reduced);
            if (best == null || (best.Reduced && !reduced) ||
                (best.Reduced == reduced && Math.Abs(shift) < Math.Abs(best.Shift))) best = match;
        }
        return best;
    }
}
