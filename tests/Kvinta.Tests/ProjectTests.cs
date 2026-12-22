using System.Text.Json;
using Kvinta.Core.Catalog;
using Kvinta.Core.Composition;
using Kvinta.Core.Storage;
using Kvinta.Core.Theory;

namespace Kvinta.Tests;

public class ProjectTests
{
    [Fact]
    public void UndoRestoresOrderBeatsAndSelectionAndNewEditClearsRedo()
    {
        var editor = new Editor(Session.Empty);
        int changes = 0;
        editor.Changed += (_, _) => changes++;
        editor.Add(Chord.Parse("Am"), 2);
        editor.Add(Chord.Parse("G"));
        editor.Duplicate(0);
        editor.Replace(1, new Step(Chord.Parse("F"), 1));
        editor.Move(2, 0);
        Assert.Equal("G Am:2 F:1", editor.Current.Sequence);
        Assert.Equal(0, editor.Current.Selected);
        editor.Remove(0);
        editor.Clear();
        Assert.Equal(-1, editor.Current.Selected);
        Assert.Equal(7, changes);
        editor.Undo();
        Assert.Equal("Am:2 F:1", editor.Current.Sequence);
        editor.Undo();
        editor.Undo();
        Assert.Equal("Am:2 F:1 G", editor.Current.Sequence);
        Assert.Equal(1, editor.Current.Selected);
        editor.Redo();
        editor.Select(2);
        Assert.True(editor.CanRedo);
        editor.Add(Chord.Parse("Dm"));
        Assert.False(editor.CanRedo);
        editor.Open(Session.Empty);
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public void RejectedEditLeavesDocumentAndHistoryIntact()
    {
        var initial = Session.Parse(string.Join(' ', Enumerable.Repeat("C", Session.MaxSteps)));
        var editor = new Editor(initial);
        Assert.Throws<FormatException>(() => editor.Add(Chord.Parse("G")));
        Assert.Throws<FormatException>(() => editor.Apply(initial with { Selected = -1 }));
        Assert.Throws<FormatException>(() => editor.Apply(initial with { Bpm = 221 }));
        Assert.Same(initial, editor.Current);
        Assert.False(editor.CanUndo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("H")]
    [InlineData("Cmaj13")]
    [InlineData("G/B")]
    [InlineData("C:9")]
    [InlineData("C:0")]
    [InlineData("C:2:1")]
    [InlineData("Am:-1")]
    public void InvalidChordInputExplainsFailure(string text) =>
        Assert.Throws<FormatException>(() => Session.Parse(text));

    [Fact]
    public void StoresEverySettingAndRemainsPortable()
    {
        var session = Session.Parse("C#m7:1 F#7:3 Bmaj7:8", MusicalKey.Parse("B")) with
        {
            Instrument = Instrument.Pad,
            Rhythm = Rhythm.Arpeggio,
            Bpm = 107,
            Selected = 2,
            Loop = true
        };
        var json = SessionStore.Serialize(session);
        Assert.Contains("C#m7:1", json);
        Assert.Contains("arpeggio", json);
        var loaded = SessionStore.Deserialize(json);
        Assert.Equal(session.Steps.ToArray(), loaded.Steps.ToArray());
        Assert.Equal(session, loaded with { Steps = session.Steps });
        Assert.Equal(1, JsonDocument.Parse(json).RootElement.GetProperty("version").GetInt32());
        Assert.Empty(SessionStore.Deserialize(SessionStore.Serialize(Session.Empty)).Steps);
        var folder = Directory.CreateTempSubdirectory("KvintaTest");
        try
        {
            var path = Path.Combine(folder.FullName, "Моя песня.json");
            SessionStore.Save(path, session);
            Assert.Equal(session.Sequence, SessionStore.Load(path).Sequence);
            Assert.Throws<IOException>(() => AtomicFile.Write(path, stream =>
            {
                stream.WriteByte(42);
                throw new IOException("Запись прервана.");
            }));
            Assert.Equal(json, File.ReadAllText(path));
            Assert.Single(folder.GetFiles());
            var settingsPath = Path.Combine(folder.FullName, "prefs.json");
            var prefs = new Preferences(Appearance.Light, 31, false, true, false);
            Assert.Equal(new Preferences(), SessionStore.LoadPreferences(settingsPath));
            SessionStore.SavePreferences(settingsPath, prefs);
            Assert.Equal(prefs, SessionStore.LoadPreferences(settingsPath));
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"version\":2}")]
    [InlineData("{\"version\":1,\"chords\":null}")]
    [InlineData("{\"version\":1,\"key\":\"F\",\"bpm\":90,\"chords\":[null]}")]
    [InlineData("{\"version\":1,\"key\":\"C\",\"chords\":[\"F\"],\"bpm\":90,\"selected\":10}")]
    [InlineData("{\"version\":1,\"key\":\"C\",\"chords\":[\"F\"],\"bpm\":90,\"instrument\":\"bad\"}")]
    public void InvalidJsonCannotCreateABrokenDocument(string json) =>
        Assert.Throws<FormatException>(() => SessionStore.Deserialize(json));

    [Fact]
    public void ANewChordUsesOneBarUnlessItsLengthWasSpecified()
    {
        var editor = new Editor(Session.Empty with { Rhythm = Rhythm.Waltz });
        var c = Chord.Parse("C");
        var predicted = Harmony.Preview(editor.Current, c);
        editor.Add(c);
        Assert.Equal(3, editor.Current.TotalBeats);
        Assert.Equal(predicted, Harmony.Describe(editor.Current));
        editor.Add(Chord.Parse("G"), 4);
        editor.Apply(editor.Current with { Rhythm = Rhythm.Reggae });
        editor.Add(c);
        Assert.Equal("C:3 G C", editor.Current.Sequence);
        Assert.Equal("C:3 G C", SessionStore.Deserialize(SessionStore.Serialize(editor.Current)).Sequence);
    }

    [Fact]
    public void AllPresetsSurviveStateRoundTripAndHaveExplanations()
    {
        foreach (var preset in Presets.All)
        {
            var session = preset.Session;
            Assert.Equal(session.Sequence, SessionStore.Deserialize(SessionStore.Serialize(session)).Sequence);
            Assert.NotEmpty(Harmony.Describe(session).Explanation);
        }
    }

    [Fact]
    public void SongSearchDistinguishesOriginalTranspositionTriadsAndFragment()
    {
        var pop = Session.Parse("C G Am F");
        var matches = SongCatalog.Find(pop);
        Assert.Equal("Let It Be", matches[0].Song.Title);
        Assert.Equal(MatchKind.Exact, matches[0].Kind);
        var u2 = Assert.Single(matches, m => m.Song.Artist == "U2");
        Assert.Equal(2, u2.Shift);
        Assert.Equal(MatchKind.Transposed, u2.Kind);
        var shifted = SongCatalog.Find(pop.Transpose(2));
        Assert.Equal("U2", shifted[0].Song.Artist);
        Assert.Equal(MatchKind.Exact, shifted[0].Kind);
        var extensions = SongCatalog.Find(Session.Parse("Cmaj7 G7 Am7 Fmaj7"));
        Assert.All(extensions, match => Assert.Equal(MatchKind.Triads, match.Kind));
        var longer = SongCatalog.Find(Session.Parse("Bdim Dm C G Am F"));
        var beatles = Assert.Single(longer, m => m.Song.Title == "Let It Be");
        Assert.Equal(MatchKind.Fragment, beatles.Kind);
        Assert.Equal(2, beatles.EditorStart);
        Assert.Equal(4, beatles.Count);
    }

    [Fact]
    public void SongSearchDoesNotReorderOrIgnoreChordQuality()
    {
        Assert.Empty(SongCatalog.Find(Session.Parse("C")));
        Assert.Empty(SongCatalog.Find(Session.Empty));
        Assert.DoesNotContain(SongCatalog.Find(Session.Parse("C Am G F")), m => m.Song.Title == "Let It Be");
        Assert.DoesNotContain(SongCatalog.Find(Session.Parse("C G A F")), m => m.Song.Title == "Let It Be");
        var chorus = SongCatalog.Find(Session.Parse("Em C G D"));
        var verse = SongCatalog.Find(Session.Parse("C G D Em"));
        Assert.Contains(chorus, m => m.Song is { Title: "Выхода нет", Part: "Припев" });
        Assert.Contains(verse, m => m.Song is { Title: "Выхода нет", Part: "Куплет" });
        Assert.DoesNotContain(chorus, m => m.Song is { Title: "Выхода нет", Part: "Куплет" });
    }

    [Fact]
    public void CatalogTextSearchHandlesPastedChordsAndDifferentKeyboards()
    {
        Assert.Contains(SongCatalog.Search("  C —  G | Am — F"), s => s.Title == "Let It Be");
        Assert.Contains(SongCatalog.Search("F♯m D A E"), s => s.Title == "Numb");
        Assert.Contains(SongCatalog.Search("Don't Stop"), s => s.Artist == "Journey");
        Assert.Single(SongCatalog.Search("Би 2", SongCatalog.All.Where(s => s.Part == "Припев в разборе")));
        Assert.Equal(2, SongCatalog.Search("сплин").Count());
        Assert.Equal(SongCatalog.All.Length, SongCatalog.Search(null).Count());
    }

    [Fact]
    public void EveryCatalogEntryHasASourceAndMatchesItsOwnProgressionInEveryKey()
    {
        Assert.NotEmpty(SongCatalog.All);
        foreach (var song in SongCatalog.All)
        {
            Assert.Equal("https", song.Source.Scheme);
            Assert.NotEmpty(song.Artist);
            Assert.NotEmpty(song.Part);
            for (int shift = 0; shift < 12; shift++)
            {
                var query = song.Example.Transpose(shift);
                var match = Assert.Single(SongCatalog.Find(query), m => m.Song == song);
                Assert.Equal(shift == 0 ? MatchKind.Exact : MatchKind.Transposed, match.Kind);
                Assert.Equal(song.Example.Sequence, query.Transpose(match.Shift).Sequence);
            }
        }
    }
}
