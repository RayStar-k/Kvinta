using System.Globalization;
using Kvinta.Core.Composition;
using Kvinta.Core.Theory;

namespace Kvinta.Core.Storage;

public sealed record LaunchOptions(Session Session, string? StatePath, string Command, bool Json,
    string? Save = null, string? Wave = null, string? Midi = null)
{
    public const string Help = """
        Kvinta.Desktop [путь.json | --preset pop | --chords "C G Am F" | --empty] [параметры]
        Kvinta.Cli [analyze | play | export | presets | catalog | circle] [параметры]
        --state файл.json       Открыть сеанс
        --key C или --key Am    Установить тональность анализа без переноса аккордов
        --transpose N           Перенести аккорды и тональность на N полутонов
        --bpm N                 Темп от 40 до 220
        --instrument имя        piano, guitar, electric, pad
        --rhythm имя            block, arpeggio, pulse, strum6, strum8, reggae,
                                shuffle, bossa, triplets, waltz
        --loop                  Повтор в окне приложения

        В консоли доступны --save файл.json, --wav файл.wav, --midi файл.mid и --json.
        Пример длительностей в четвертях — --chords "Dm7:2 G7:2 Cmaj7" (по умолчанию 4).
        """;

    public static LaunchOptions Parse(IReadOnlyList<string> args, bool desktop = false)
    {
        string? source = null, value = null, save = null, wave = null, midi = null;
        string command = desktop ? "desktop" : "analyze";
        MusicalKey? key = null;
        int? bpm = null;
        int shift = 0;
        Instrument? instrument = null;
        Rhythm? rhythm = null;
        bool json = false, loop = false;
        int index = 0;
        if (!desktop && args.Count > 0 && args[0] is "analyze" or "play" or "export" or "catalog" or "presets" or "circle")
            command = args[index++];
        void SetSource(string type, string? arg)
        {
            if (source != null) throw new FormatException("Выберите один источник аккордов — файл, пример или строку.");
            source = type;
            value = arg;
        }
        while (index < args.Count)
        {
            string item = args[index++];
            string Next()
            {
                if (index >= args.Count || args[index].StartsWith("--", StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(args[index]))
                    throw new FormatException($"Для параметра {item} нужно значение.");
                return args[index++];
            }
            switch (item)
            {
                case "--state": case "--preset": case "--chords": SetSource(item, Next()); break;
                case "--empty": SetSource(item, null); break;
                case "--key": key = MusicalKey.Parse(Next()); break;
                case "--bpm": bpm = Number(Next(), item); break;
                case "--transpose": shift = Number(Next(), item); break;
                case "--instrument": instrument = Choice<Instrument>(Next()); break;
                case "--rhythm": rhythm = Choice<Rhythm>(Next()); break;
                case "--loop" when desktop: loop = true; break;
                case "--json" when !desktop: json = true; break;
                case "--save" when !desktop: save = Next(); break;
                case "--wav" when !desktop: wave = Next(); break;
                case "--midi" when !desktop: midi = Next(); break;
                default:
                    if (!item.StartsWith('-') && item.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                        SetSource("--state", item);
                    else throw new FormatException($"Неизвестный параметр «{item}».");
                    break;
            }
        }

        string? statePath = source == "--state" ? Path.GetFullPath(value!) : null;
        var basis = source switch
        {
            "--state" => SessionStore.Load(statePath!),
            "--chords" => Session.Parse(value!, key),
            "--preset" => Presets.Find(value!).Session,
            "--empty" => Session.Empty,
            _ => Presets.All[0].Session
        };
        var session = (basis with
        {
            Key = key ?? basis.Key,
            Bpm = bpm ?? basis.Bpm,
            Instrument = instrument ?? basis.Instrument,
            Rhythm = rhythm ?? basis.Rhythm,
            Loop = loop || basis.Loop
        }).Transpose(shift).Validate();

        if (command == "export" && save == null && wave == null && midi == null)
            throw new FormatException("Укажите хотя бы один путь через --wav, --midi или --save.");
        var paths = new[] { save, wave, midi }.OfType<string>().Select(Path.GetFullPath).ToArray();
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        if (paths.Length != paths.Distinct(comparer).Count())
            throw new FormatException("Укажите разные пути для JSON, WAV и MIDI.");
        if (statePath != null && new[] { wave, midi }.OfType<string>().Select(Path.GetFullPath).Contains(statePath, comparer))
            throw new FormatException("Выберите для записи звука или нот путь, отличный от исходного сеанса.");
        if (session.Steps.IsEmpty && (command == "play" || wave != null || midi != null))
            throw new FormatException("Для воспроизведения и экспорта звука нужен хотя бы один аккорд.");
        return new(session, statePath, command, json, save, wave, midi);
    }

    private static int Number(string value, string option) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n :
            throw new FormatException($"Для {option} нужно целое число.");

    private static T Choice<T>(string text) where T : struct, Enum =>
        Enum.GetNames<T>().Contains(text, StringComparer.OrdinalIgnoreCase)
            ? Enum.Parse<T>(text, ignoreCase: true)
            : throw new FormatException($"Вместо «{text}» выберите {string.Join(", ", Enum.GetNames<T>())}.");
}
