using System.Collections.Immutable;
using Kvinta.Core.Theory;

namespace Kvinta.Core.Composition;

public sealed record Preset(string Id, string Title, Session Session);

public static class Presets
{
    public static ImmutableArray<Preset> All { get; } =
    [
        Make("pop", "Поп-баллада", "C", "C G Am F", 96),
        Make("minor", "Минорный поп", "Am", "Am F C G", 108, Instrument.Guitar, Rhythm.Arpeggio),
        Make("jazz", "Джазовый оборот", "C", "Dm7:2 G7:2 Cmaj7", 84, Instrument.Electric),
        Make("descent", "Андалусская каденция", "Am", "Am G F E", 112, Instrument.Guitar, Rhythm.Pulse),
        Make("retro", "Ду-воп", "C", "C Am F:2 G:2", 88, Instrument.Electric, Rhythm.Arpeggio),
        Make("rock", "Рок-н-ролл", "A", "A:2 D:2 E:2 D:2", 136, Instrument.Guitar, Rhythm.Pulse),
        Make("cinema", "Саундтрек", "Em", "Cmaj7 G Dsus4 Em7", 74, Instrument.Pad),
        Make("canon", "Канон", "D", "D:2 A:2 Bm:2 F#m:2 G:2 D:2 G:2 A:2", 72, Instrument.Piano, Rhythm.Arpeggio),
        Make("blues", "Блюз в 12 тактов", "A", "A7 A7 A7 A7 D7 D7 A7 A7 E7 D7 A7 E7", 110,
            Instrument.Electric, Rhythm.Pulse),
        Make("waltz", "Вальс в три доли", "Am", "Am:3 Dm:3 E7:3 Am:3", 114, Instrument.Piano, Rhythm.Waltz)
    ];

    public static Preset Find(string id) =>
        All.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? throw new FormatException($"Неизвестный пример «{id}». Доступны {string.Join(", ", All.Select(p => p.Id))}.");

    private static Preset Make(string id, string name, string key, string chordText, int bpm,
        Instrument instrument = Instrument.Piano, Rhythm rhythm = Rhythm.Block) =>
        new(id, name, Session.Parse(chordText, MusicalKey.Parse(key)) with
        { Bpm = bpm, Instrument = instrument, Rhythm = rhythm });
}
