using Kvinta.Core.Composition;
using Kvinta.Core.Theory;

namespace Kvinta.Tests;

public class TheoryTests
{
    [Fact]
    public void CircleCoversAllKeysAndParallelPairs()
    {
        Assert.Equal("C G D A E B F# Db Ab Eb Bb F", string.Join(" ", MusicalKey.Circle));
        Assert.Equal("Am Em Bm F#m C#m G#m D#m Bbm Fm Cm Gm Dm",
            string.Join(" ", MusicalKey.Circle.Select(k => k.Relative)));
        for (int i = 0; i < 12; i++)
        {
            var key = MusicalKey.Circle[i];
            Assert.Equal(key.Transpose(7), MusicalKey.Circle[(i + 1) % 12]);
            Assert.Equal(key.Transpose(5), MusicalKey.Circle[(i + 11) % 12]);
            Assert.Equal(key, key.Relative.Relative);
            Assert.Equal(key.Relative.Tonic, key.At(6));
            Assert.Equal(key.Tonic, key.Relative.At(3));
        }
    }

    [Theory]
    [InlineData("C", "C Dm Em F G Am Bdim", "I ii iii IV V vi vii°")]
    [InlineData("Am", "Am Bdim C Dm Em F G", "i ii° III iv v VI VII")]
    [InlineData("F#", "F# G#m A#m B C# D#m E#dim", "I ii iii IV V vi vii°")]
    [InlineData("Bbm", "Bbm Cdim Db Ebm Fm Gb Ab", "i ii° III iv v VI VII")]
    public void DegreeNamesUseTheKeySignature(string tonic, string expected, string degrees)
    {
        var key = MusicalKey.Parse(tonic);
        var triads = Enumerable.Range(1, 7).Select(i => key.At(i)).ToArray();
        Assert.Equal(expected, string.Join(" ", triads.Select(key.Symbol)));
        Assert.Equal(degrees, string.Join(" ", triads.Select(key.Degree)));
    }

    [Theory]
    [InlineData("C", "Cmaj7", "C E G B")]
    [InlineData("Eb", "Bb7", "Bb D F Ab")]
    [InlineData("F#", "F#maj7", "F# A# C# E#")]
    [InlineData("Bbm", "Ebm7", "Eb Gb Bb Db")]
    [InlineData("G#m", "D#7", "D# F## A# C#")]
    [InlineData("C", "Bø7", "B D F A")]
    [InlineData("C", "Cadd9", "C E G D")]
    [InlineData("C", "G♯m", "G# B D#")]
    [InlineData("F", "B♭sus4", "Bb Eb F")]
    public void NotesAreCorrectlySpelled(string key, string chord, string expected) =>
        Assert.Equal(expected, string.Join(" ", MusicalKey.Parse(key).Notes(Chord.Parse(chord))));

    [Fact]
    public void HarmonicMinorLeadingTonesResolveToTheTonicInAllKeys()
    {
        foreach (var key in MusicalKey.Circle.Select(major => major.Relative))
        {
            var chord = new Chord(key.Root - 1, ChordKind.Diminished7);
            Assert.Equal("♯vii°7", key.Degree(chord));
            Assert.Equal(chord, Chord.Parse(key.Symbol(chord)));
            var session = new Session(key, [new Step(chord)], 0);
            Assert.Equal(key.Tonic, Harmony.Suggest(session)[0].Chord);
        }
        Assert.Equal("G#dim", MusicalKey.Parse("Am").Symbol(Chord.Parse("Abdim")));
        Assert.Equal("C##dim7", MusicalKey.Parse("D#m").Symbol(Chord.Parse("Ddim7")));
        Assert.Equal("♭VII", MusicalKey.Parse("C").Degree(Chord.Parse("Bb")));
        Assert.Equal("♯v", MusicalKey.Parse("C").Degree(Chord.Parse("G#m")));
    }

    [Fact]
    public void EveryKeyAndChordKindCanRoundTripAndTranspose()
    {
        foreach (var key in MusicalKey.Circle.SelectMany(k => new[] { k, k.Relative }))
        {
            Assert.Equal(key, MusicalKey.Parse(key.ToString()));
            foreach (int i in Enumerable.Range(1, 7))
            {
                Assert.True(key.Contains(key.At(i)));
                Assert.True(key.Contains(key.At(i, true)));
                Assert.Equal(key.At(i), key.At(i, true).Triad);
            }
            foreach (var kind in Enum.GetValues<ChordKind>())
                for (int root = 0; root < 12; root++)
                {
                    var chord = new Chord(root, kind);
                    Assert.Equal(chord, Chord.Parse(key.Symbol(chord)));
                    Assert.Equal(chord, chord.Transpose(-19).Transpose(19));
                    Assert.False(string.IsNullOrEmpty(key.Degree(chord)));
                    Assert.Equal(chord.Intervals.Length, key.Notes(chord).Length);
                }
        }
    }

    [Theory]
    [InlineData("C G Am F", "C")]
    [InlineData("Am F C G", "Am")]
    [InlineData("Dm7 G7 Cmaj7", "C")]
    [InlineData("Em D C B", "Em")]
    [InlineData("D A Bm G", "D")]
    public void EstimatesLikelyTonic(string input, string expected) =>
        Assert.Equal(expected, Session.Parse(input).Key.ToString());

    [Fact]
    public void SuggestionsDependOnLastChordAndIncludeAReason()
    {
        Assert.Equal("F", Harmony.Suggest(Session.Parse("C G Am"))[0].Chord.ToString());
        Assert.Equal("C", Harmony.Suggest(Session.Parse("Dm7 G7", MusicalKey.Parse("C")))[0].Chord.ToString());
        Assert.Equal("Am", Harmony.Suggest(Session.Parse("Am G F E"))[0].Chord.ToString());
        foreach (var key in MusicalKey.Circle.SelectMany(k => new[] { k, k.Relative }))
            foreach (var degree in Enumerable.Range(1, 7))
            {
                var session = new Session(key, [new Step(key.At(degree))], 0);
                var suggestions = Harmony.Suggest(session);
                Assert.Equal(3, suggestions.DistinctBy(s => s.Chord).Count());
                Assert.All(suggestions, s =>
                {
                    Assert.NotEqual(session.Steps[0].Chord, s.Chord);
                    Assert.NotEmpty(s.Reason);
                });
            }
    }

    [Fact]
    public void HintsExplainOrderAndPaceAndRespectTransposition()
    {
        var pop = Session.Parse("C G Am F");
        var mood = Harmony.Describe(pop);
        Assert.Equal("Светлая грусть", mood.Title);
        Assert.Contains("Am", mood.Explanation);
        Assert.Equal(mood.Title, Harmony.Describe(pop.Transpose(4)).Title);
        Assert.NotEqual(mood.Title, Harmony.Describe(Session.Parse("Am F C G")).Title);
        Assert.NotEqual(mood.Performance, Harmony.Describe(pop with { Bpm = 145 }).Performance);
        Assert.Contains("Начните", Harmony.Describe(Session.Empty).Title);
    }

    [Fact]
    public void EveryDegreeHasAFirstMoodAndPreviewsTheActualAdditionInEveryKey()
    {
        foreach (var key in MusicalKey.Circle.SelectMany(k => new[] { k, k.Relative }))
        {
            var start = Session.Empty with { Key = key };
            var first = Enumerable.Range(1, 7).Select(i => Harmony.Preview(start, key.At(i))!).ToArray();
            Assert.Equal(7, first.Select(m => m.Title).Distinct().Count());
            Assert.All(first, m => Assert.NotEmpty(m.Explanation));

            var session = new Session(key, [new(key.Tonic, 2), new(key.At(5, true), 6)], 0, 130);
            var editor = new Editor(session);
            for (int i = 1; i <= 7; i++)
            {
                var chord = key.At(i);
                var forecast = Harmony.Preview(editor.Current, chord);
                Assert.NotNull(forecast);
                Assert.Same(session, editor.Current);
                Assert.False(editor.CanUndo);
                editor.Add(chord);
                Assert.Equal(forecast, Harmony.Describe(editor.Current));
                editor.Undo();
            }
        }
    }

    [Theory]
    [InlineData("C", "C G Am", 4, "Светлая грусть")]
    [InlineData("C", "C Am", 4, "Нежность")]
    [InlineData("C", "Dm7 G7", 1, "Мягкая развязка")]
    [InlineData("C", "G7", 1, "Покой")]
    [InlineData("C", "G7", 6, "Драма")]
    [InlineData("Am", "E7", 1, "Покой")]
    [InlineData("Am", "Am F C", 7, "Надежда")]
    public void ForecastDependsOnTheEndingAndSurvivesTransposition(string key, string phrase, int degree, string mood)
    {
        var session = Session.Parse(phrase, MusicalKey.Parse(key));
        for (int shift = 0; shift < 12; shift++)
        {
            var moved = session.Transpose(shift);
            Assert.Equal(mood, Harmony.Preview(moved, moved.Key.At(degree))?.Title);
        }
    }

    [Fact]
    public void PreviewRespectsTheLastAvailableSlot()
    {
        var editor = new Editor(Session.Parse(string.Join(' ', Enumerable.Repeat("C", Session.MaxSteps - 1))));
        var next = Chord.Parse("Dm");
        var forecast = Harmony.Preview(editor.Current, next);
        editor.Add(next);
        Assert.Equal(forecast, Harmony.Describe(editor.Current));
        Assert.Null(Harmony.Preview(editor.Current, next));
        editor.Undo();
        Assert.Equal(forecast, Harmony.Preview(editor.Current, next));
        Assert.True(editor.CanRedo);
    }
}
