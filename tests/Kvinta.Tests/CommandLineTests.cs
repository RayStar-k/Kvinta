using System.Text.Json;
using Kvinta.Core.Composition;
using Kvinta.Core.Storage;
using Kvinta.Cli;

namespace Kvinta.Tests;

public class CommandLineTests
{
    [Theory]
    [InlineData("--bpm 0")]
    [InlineData("--bpm 300")]
    [InlineData("--bpm")]
    [InlineData("--instrument tuba")]
    [InlineData("--instrument 42")]
    [InlineData("--rhythm drum")]
    [InlineData("--preset unknown")]
    [InlineData("--preset pop --empty")]
    [InlineData("--key Cmaj7")]
    [InlineData("--unknown")]
    [InlineData("export")]
    [InlineData("play --empty")]
    [InlineData("export --wav same --midi same")]
    public void InvalidCommandsGiveUsefulErrorsWithExitCodeTwo(string arguments)
    {
        using var errors = new StringWriter();
        Assert.Equal(2, Program.Run(arguments.Split(' '), TextWriter.Null, errors));
        Assert.False(string.IsNullOrWhiteSpace(errors.ToString()));
    }

    [Fact]
    public void EveryRhythmIsAvailableFromTheCommandLineAndSurvivesSaving()
    {
        foreach (var rhythm in Enum.GetValues<Rhythm>())
        {
            string value = rhythm.ToString().ToLowerInvariant();
            Assert.Contains(value, LaunchOptions.Help);
            string[] args = ["--chords", "Am:2 Dm:3 E7", "--rhythm", value];
            var session = LaunchOptions.Parse(args).Session;
            Assert.Equal(rhythm, session.Rhythm);
            Assert.Equal(rhythm, LaunchOptions.Parse(args, desktop: true).Session.Rhythm);
            Assert.Equal(rhythm, SessionStore.Deserialize(SessionStore.Serialize(session)).Rhythm);
            Assert.Equal("Am:2 Dm:3 E7", session.Sequence);
        }
    }

    [Fact]
    public void JsonAnalysisIsMachineReadableAndNamesSources()
    {
        using var output = new StringWriter();
        int exit = Program.Run(["analyze", "--chords", "C G Am F", "--transpose", "2", "--json"], output, TextWriter.Null);
        Assert.Equal(0, exit);
        using var result = JsonDocument.Parse(output.ToString());
        var root = result.RootElement;
        Assert.Equal("D", root.GetProperty("key").GetString());
        Assert.Equal("D A Bm G", root.GetProperty("sequence").GetString());
        Assert.Equal("vi", root.GetProperty("chords")[2].GetProperty("degree").GetString());
        var first = root.GetProperty("songs")[0];
        Assert.Equal("U2", first.GetProperty("artist").GetString());
        Assert.StartsWith("https://", first.GetProperty("source").GetString());
    }

    [Fact]
    public void AnalysisIncludesTheSameSevenMoodPreviewsInTextAndJson()
    {
        using var output = new StringWriter();
        string[] args = ["analyze", "--key", "C", "--chords", "C G Am"];
        Assert.Equal(0, Program.Run([.. args, "--json"], output, TextWriter.Null));
        using var result = JsonDocument.Parse(output.ToString());
        var choices = result.RootElement.GetProperty("degreeMoods");
        Assert.Equal(7, choices.GetArrayLength());
        Assert.Equal("IV", choices[3].GetProperty("degree").GetString());
        Assert.Equal("F", choices[3].GetProperty("symbol").GetString());
        Assert.Equal("Светлая грусть", choices[3].GetProperty("title").GetString());
        Assert.Contains("Am", choices[3].GetProperty("explanation").GetString());
        output.GetStringBuilder().Clear();
        Assert.Equal(0, Program.Run(args, output, TextWriter.Null));
        foreach (var choice in choices.EnumerateArray())
            Assert.Contains(choice.GetProperty("title").GetString()!, output.ToString());
    }

    [Fact]
    public void AudioExportCannotOverwriteTheInputSession()
    {
        string path = Path.GetTempFileName();
        try
        {
            SessionStore.Save(path, Session.Parse("Am G F E"));
            foreach (string flag in new[] { "--wav", "--midi" })
            {
                Assert.Equal(2, Program.Run(["export", "--state", path, flag, path], TextWriter.Null, TextWriter.Null));
                Assert.Equal("Am G F E", SessionStore.Load(path).Sequence);
            }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ExportCanBeOpenedInDesktopAndReusedToCreateAudio()
    {
        var folder = Directory.CreateTempSubdirectory("KvintaCLI");
        try
        {
            string PathFor(string name) => Path.Combine(folder.FullName, name);
            string file = PathFor("две доли.json");
            var exit = Program.Run(["export", "--chords", "Dm7:2 G7:2 Cmaj7", "--save", file,
                "--bpm", "120", "--instrument", "guitar", "--rhythm", "arpeggio"], TextWriter.Null, TextWriter.Null);
            Assert.Equal(0, exit);
            var project = LaunchOptions.Parse([file], desktop: true).Session;
            Assert.Equal(4, project.Duration.TotalSeconds);
            Assert.Equal("Dm7:2 G7:2 Cmaj7", project.Sequence);
            Assert.Equal(Instrument.Guitar, project.Instrument);
            Assert.Equal(Rhythm.Arpeggio, project.Rhythm);
            var wave = PathFor("песня.wav");
            var midi = PathFor("песня.mid");
            exit = Program.Run(["export", "--state", file, "--wav", wave, "--midi", midi], TextWriter.Null, TextWriter.Null);
            Assert.Equal(0, exit);
            Assert.Equal(44 + 4 * 44100 * 4, new FileInfo(wave).Length);
            Assert.True(new FileInfo(midi).Length > 50);
            Assert.Equal(1, Program.Run(["--state", PathFor("none.json")], TextWriter.Null, TextWriter.Null));
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("presets", "Блюз")]
    [InlineData("catalog", "Сплин")]
    [InlineData("circle", "Bbm")]
    [InlineData("--help", "--midi")]
    public void ListsAndHelpAreAvailableWithoutGraphics(string command, string expected)
    {
        using var output = new StringWriter();
        Assert.Equal(0, Program.Run([command], output, TextWriter.Null));
        Assert.Contains(expected, output.ToString());
    }
}
