using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kvinta.Core.Catalog;
using Kvinta.Core.Composition;
using Kvinta.Core.Storage;
using Kvinta.Core.Theory;
using Kvinta.Sound;

namespace Kvinta.Cli;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        return Run(args, Console.Out, Console.Error);
    }

    internal static int Run(string[] args, TextWriter output, TextWriter error)
    {
        try
        {
            if (args.Any(a => a is "--help" or "-h" or "help"))
            {
                output.WriteLine(LaunchOptions.Help);
                return 0;
            }
            var options = LaunchOptions.Parse(args);
            var session = options.Session;
            void Print(object result, IEnumerable<string> lines)
            {
                if (options.Json) output.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
                else foreach (var line in lines) output.WriteLine(line);
            }

            if (options.Save != null) SessionStore.Save(options.Save, session);
            if (options.Wave != null) AtomicFile.Write(options.Wave, s => WaveWriter.Write(s, session));
            if (options.Midi != null) AtomicFile.Write(options.Midi, s => MidiWriter.Write(s, session));
            switch (options.Command)
            {
                case "catalog":
                    Print(SongCatalog.All.Select(s => new { s.Title, s.Artist, s.Part, s.Chords, s.Source }),
                        SongCatalog.All.Select(s => $"{s.Artist} — {s.Title} · {s.Part} · {s.Chords} · {s.Source}"));
                    break;
                case "presets":
                    Print(Presets.All.Select(p => new { p.Id, p.Title, p.Session.Sequence }),
                        Presets.All.Select(p => $"{p.Id,-10} {p.Title} · {p.Session.Sequence}"));
                    break;
                case "circle":
                    var pairs = MusicalKey.Circle.Select(k => new { Major = k.ToString(), Minor = k.Relative.ToString() });
                    Print(pairs, pairs.Select(p => $"{p.Major,-4} {p.Minor}"));
                    break;
                case "export":
                    var files = new[] { options.Save, options.Wave, options.Midi }.OfType<string>().ToArray();
                    Print(new { Files = files }, files.Select(f => $"Сохранено в {f}"));
                    break;
                default:
                    var key = session.Key;
                    var mood = Harmony.Describe(session);
                    var chords = session.Steps.Select(s => new
                    {
                        Symbol = key.Symbol(s.Chord),
                        Degree = key.Degree(s.Chord),
                        Notes = key.Notes(s.Chord),
                        s.Beats,
                        InKey = key.Contains(s.Chord)
                    }).ToArray();
                    var suggestions = Harmony.Suggest(session).Select(s => new
                    {
                        Symbol = key.Symbol(s.Chord),
                        s.Intent,
                        s.Reason
                    }).ToArray();
                    var degreeMoods = Enumerable.Range(1, 7).Select(i => key.At(i)).Select(chord =>
                    {
                        var forecast = Harmony.Preview(session, chord);
                        return new
                        {
                            Degree = key.Degree(chord),
                            Symbol = key.Symbol(chord),
                            Title = forecast?.Title,
                            Explanation = forecast?.Explanation
                        };
                    }).Where(d => d.Title != null).ToArray();
                    var songs = SongCatalog.Find(session).Select(m => new
                    {
                        m.Song.Artist,
                        m.Song.Title,
                        m.Song.Part,
                        m.Song.Chords,
                        m.Kind,
                        m.Shift,
                        m.Description,
                        m.Song.Source
                    }).ToArray();
                    Print(new
                    {
                        Key = key.ToString(),
                        session.Bpm,
                        session.Instrument,
                        session.Rhythm,
                        session.Sequence,
                        Seconds = session.Duration.TotalSeconds,
                        Chords = chords,
                        Mood = mood,
                        DegreeMoods = degreeMoods,
                        Suggestions = suggestions,
                        Songs = songs
                    },
                    [
                        $"{key.Name} · {session.Bpm} BPM · {session.Instrument} · {session.Rhythm} · {session.Duration.TotalSeconds:0.##} с",
                        .. chords.Select(c => $"{c.Symbol,-8} {c.Degree,-6} {string.Join(" ", c.Notes),-15} × {c.Beats}"),
                        $"Возможное настроение — {mood.Title}. {mood.Explanation} {mood.Performance}",
                        degreeMoods.Length == 0 ? "Ряд заполнен." : "Настроение после выбора ступени",
                        .. degreeMoods.Select(d => $"  {d.Degree,-5} {d.Symbol,-6} — {d.Title}"),
                        "Дальше можно сыграть",
                        .. suggestions.Select(s => $"  {s.Symbol} — {s.Reason}"),
                        songs.Length > 0 ? "Примеры в песнях" : "В каталоге совпадений пока нет.",
                        .. songs.Select(s => $"  {s.Artist} — {s.Title} · {s.Part} · {s.Chords} · {s.Description}")
                    ]);
                    if (options.Command == "play") Play(session);
                    break;
            }
            return 0;
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or IOException
            or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            error.WriteLine($"Квинта — {ex.Message}");
            return ex is FormatException or ArgumentException ? 2 : 1;
        }
    }

    private static void Play(Session session)
    {
        using var player = new Playback();
        player.Start(session with { Loop = false }, 80);
        while (player.State != PlaybackState.Stopped)
        {
            Thread.Sleep(20);
            player.Pump();
        }
    }
}
