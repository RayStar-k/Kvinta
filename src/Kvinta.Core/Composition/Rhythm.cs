namespace Kvinta.Core.Composition;

public enum Rhythm { Block, Arpeggio, Pulse, Strum6, Strum8, Reggae, Shuffle, Bossa, Triplets, Waltz }

public static class Rhythms
{
    public static int BeatsPerBar(this Rhythm rhythm) => rhythm == Rhythm.Waltz ? 3 : 4;

    public static string Name(this Rhythm rhythm) => rhythm switch
    {
        Rhythm.Block => "Аккорды",
        Rhythm.Arpeggio => "Перебор",
        Rhythm.Pulse => "Пульс",
        Rhythm.Strum6 => "Шестёрка",
        Rhythm.Strum8 => "Восьмёрка",
        Rhythm.Reggae => "Регги",
        Rhythm.Shuffle => "Шаффл",
        Rhythm.Bossa => "Босса-нова",
        Rhythm.Triplets => "Триоли",
        Rhythm.Waltz => "Вальс",
        _ => throw new ArgumentOutOfRangeException(nameof(rhythm))
    };

    public static string Description(this Rhythm rhythm) => rhythm switch
    {
        Rhythm.Block => "Ноты аккорда звучат вместе и тянутся до смены гармонии.",
        Rhythm.Arpeggio => "Перебор связывает ноты в плавную линию.",
        Rhythm.Pulse => "Бас и короткие аккорды по очереди подчёркивают пульс.",
        Rhythm.Strum6 => "Шесть взмахов за такт. После второго удара вниз следуют два удара вверх с паузой между ними.",
        Rhythm.Strum8 => "Восемь взмахов за такт. Быстрые пары ударов чередуются с длинными акцентами.",
        Rhythm.Reggae => "Бас отмечает сильные доли, а короткие аккорды звучат между ударами пульса.",
        Rhythm.Shuffle => "Длинная и короткая ноты делят каждую долю в пропорции два к одному.",
        Rhythm.Bossa => "Ровный бас держит пульс, а аккорды вступают со смещением и перетекают через долю.",
        Rhythm.Triplets => "На каждую долю приходятся три ровных звука перебора.",
        Rhythm.Waltz => "На «раз» звучит бас, на «два» и «три» отвечают лёгкие аккорды.",
        _ => throw new ArgumentOutOfRangeException(nameof(rhythm))
    };
}
