using Kvinta.Core.Composition;

namespace Kvinta.Core.Theory;

public sealed record Mood(string Title, string Explanation, string Performance);
public sealed record Suggestion(Chord Chord, string Intent, string Reason);

/// <summary>Interpretations for a musician, not a statistical prediction of a listener's emotions.</summary>
public static class Harmony
{
    /// <summary>Analyse the same step the editor would append, without changing the document or its history.</summary>
    public static Mood? Preview(Session session, Chord next) =>
        session.Steps.Length >= Session.MaxSteps ? null : Describe(session.Append(next));

    public static Mood Describe(Session session)
    {
        if (session.Steps.IsEmpty)
            return new("Начните с аккорда", "Нажмите на сектор круга или выберите готовый пример.", "");
        var chords = session.Steps.Select(s => s.Chord).ToArray();
        var key = session.Key;
        var last = chords[^1];
        var triads = chords.Select(c => c.Triad).ToArray();
        bool EndsOn(int semitones, ChordKind kind = ChordKind.Major) =>
            last.Triad == new Chord(key.Root + semitones, kind);
        var pace = session.Bpm switch
        {
            <= 75 => "Медленный темп оставляет больше пространства между ударами.",
            >= 125 => "Быстрый темп добавляет энергии.",
            _ when session.Rhythm != Rhythm.Block => session.Rhythm.Description(),
            _ => "Умеренный темп даёт услышать смену гармонии."
        };
        Mood Hint(string title, string reason) => new(title, reason, pace);
        // Match common harmonic shapes by pitch differences, also after transposition.
        if (Follows(triads, "pop"))
            return Hint("Светлая грусть", $"После двух мажорных аккордов появляется {key.Symbol(chords[2])}. " +
                $"Финальный {key.Symbol(last)} смягчает этот контраст и оставляет место для повтора.");
        if (Follows(triads, "minor"))
            return Hint("Надежда", "Минор в начале сменяется тремя мажорными аккордами. " +
                "Линия постепенно светлеет, а при повторе снова уходит в минор.");
        if (Follows(triads, "descent"))
            return Hint("Драматизм", $"Бас спускается по ступеням. Мажорный {key.Symbol(last)} в конце " +
                $"тянется обратно к {key.Symbol(chords[0])}.");
        if (Follows(triads, "retro"))
            return Hint("Тёплая ностальгия", "Первые два аккорда делят две ноты. Переход в минор получается мягким, " +
                "а последняя доминанта зовёт к повтору.");
        if (Follows(triads, "jazz"))
            return Hint("Мягкая развязка", $"Корни идут по квинтам вниз. Напряжение {key.Symbol(chords[1])} " +
                $"разрешается в {key.Symbol(last)}.");
        if (Follows(triads, "canon"))
            return Hint("Спокойное движение", "Первые два аккорда задают ход, который повторяется на ступень ниже. " +
                "Финальная доминанта готовит следующий круг.");
        if (Follows(triads, "blues"))
            return Hint("Блюзовый драйв", "Смена трёх опор делит двенадцать тактов на три фразы. " +
                "Доминанта в конце подводит к новому куплету.");

        // A familiar ending can change the colour of the whole phrase, even after a borrowed chord.
        for (int degree = 1; degree <= 7; degree++)
            if (last == key.At(degree))
                return DescribeDegree(session, degree, pace);

        if (chords.Length == 1)
        {
            string notes = $"В аккорде {key.Symbol(last)} звучат {string.Join(", ", key.Notes(last))}.";
            return key.Contains(last)
                ? Hint(last.Description, $"{notes} Добавьте второй аккорд, чтобы услышать переход.")
                : Hint("Неожиданный поворот", $"{notes} Часть звуков выходит за пределы гаммы «{key.Name}».");
        }

        if (last.Triad.Kind == ChordKind.Diminished || last.Kind == ChordKind.Augmented)
            return Hint("Напряжение", $"Неустойчивая квинта в {key.Symbol(last)} усиливает ожидание следующего аккорда.");
        if (last.Kind is ChordKind.Sus2 or ChordKind.Sus4)
            return Hint("Ожидание", $"В {key.Symbol(last)} вместо терции звучит соседняя нота. " +
                "Попробуйте вернуть терцию и сравните звучание.");
        if (triads[^1] == key.Tonic && triads[^2] == new Chord(key.Root + 7))
            return Hint(key.Minor ? "Задумчивость" : "Завершённость",
                $"Переход {key.Symbol(chords[^2])} → {key.Symbol(last)} возвращает к тонике. " +
                "На этом месте можно завершить фразу.");
        if (EndsOn(7) || last.Kind == ChordKind.Dominant7)
            return Hint("Предвкушение", $"После {key.Symbol(last)} хочется услышать разрешение. " +
                $"Попробуйте следующий аккорд с основным тоном {Pitch.Name((last.Root + 5) % 12, key.Minor)}.");
        if (chords.Any(c => !key.Contains(c)))
        {
            var outside = chords.First(c => !key.Contains(c));
            return Hint("Неожиданный поворот", $"{key.Symbol(outside)} добавляет ноты за пределами гаммы " +
                $"«{key.Name}». На их фоне возвращение к тонике будет заметнее.");
        }
        if (MostlyMinor(session))
            return Hint(session.Bpm >= 125 ? "Волнение" : "Задумчивость",
                "Минорные аккорды занимают не меньше половины фразы. Попробуйте дольше задержаться на мажоре.");
        return Hint("Мечтательность", "Дополнительные звуки над трезвучием окрашивают гармонию. " +
            "Сравните этот вариант с простыми трезвучиями.");
    }

    private static bool MostlyMinor(Session session) =>
        session.Steps.Where(s => s.Chord.Triad.Kind == ChordKind.Minor).Sum(s => s.Beats) * 2 >= session.TotalBeats;

    private static Mood DescribeDegree(Session session, int degree, string pace)
    {
        var key = session.Key;
        var steps = session.Steps;
        var last = steps[^1].Chord;
        var symbol = key.Symbol(last);
        Chord? previous = steps.Length > 1 ? steps[^2].Chord : null;
        var from = previous?.Triad;
        bool fast = session.Bpm >= 125;

        Mood Hint(string title, string reason)
        {
            if (previous == null)
                reason += $" В аккорде {symbol} звучат {string.Join(", ", key.Notes(last))}.";
            return new(title, reason, pace);
        }

        if (previous is { } source &&
            (from == new Chord(key.Root + 7) || from == new Chord(key.Root - 1, ChordKind.Diminished)))
        {
            if (degree == 1)
                return Hint("Покой", $"В ходе {key.Symbol(source)} → {symbol} напряжение разрешается в тонику. " +
                    "Здесь можно закончить фразу.");
            if (degree == 6)
                return Hint(key.Minor ? "Надежда" : "Драма",
                    $"После {key.Symbol(source)} ждёшь тонику {key.Symbol(key.Tonic)}, но звучит {symbol}. " +
                    "Такой прерванный оборот оставляет фразу открытой.");
        }
        if (degree == 1 && from == key.At(4))
            return Hint("Уют", $"В переходе с четвёртой ступени на {symbol} сохраняется общий звук. " +
                "Возвращение к тонике звучит мягко.");
        if (degree == 1 && previous.HasValue && !key.Contains(previous.Value))
            return Hint("Покой", $"После нот за пределами гаммы возвращение к тонике {symbol} особенно заметно.");
        if (degree == 5 && !key.Minor && (from == key.At(2) || from == key.At(4)))
            return Hint("Накал", $"Переход {key.Symbol(from.Value)} → {symbol} усиливает тягу к тонике {key.Symbol(key.Tonic)}.");
        if (degree == 4 && !key.Minor && from == key.At(6))
            return Hint("Нежность", $"У {key.Symbol(from.Value)} и {symbol} две общие ноты. Минор мягко переходит в мажор.");
        if (from == key.Tonic && last == key.Relative.Tonic)
            return Hint(key.Minor ? "Радость" : "Грусть",
                $"У {key.Symbol(key.Tonic)} и {symbol} две общие ноты. " +
                (key.Minor ? "Переход в параллельный мажор осветляет фразу." : "Переход в параллельный минор смягчает яркость мажора."));
        if (last.Kind == ChordKind.Diminished)
            return Hint("Тревога", $"Уменьшённая квинта в {symbol} создаёт напряжение. Хочется услышать, куда оно разрешится.");

        bool mostlyMinor = MostlyMinor(session);
        if (mostlyMinor && degree == (key.Minor ? 6 : 1))
            return Hint("Надежда", $"Минор занимает не меньше половины фразы. На этом фоне мажорный {symbol} звучит особенно светло.");

        return (key.Minor, degree) switch
        {
            (false, 1) => Hint("Покой", $"Мажорная тоника {symbol} даёт ощущение устойчивости и ясности."),
            (false, 2) => Hint("Тоска", $"Минорный {symbol} на второй ступени уводит от тоники и готовит переход к доминанте."),
            (false, 3) => Hint("Мечты", $"У {symbol} две общие ноты с мажорной тоникой. Минорная окраска звучит мягко и задумчиво."),
            (false, 4) => Hint("Тепло", $"Мажорный {symbol} на четвёртой ступени сохраняет основной звук тональности, но открывает новую фразу."),
            (false, 5) => Hint(fast ? "Азарт" : "Волнение", $"Доминанта {symbol} усиливает ожидание. Попробуйте разрешить её в {key.Symbol(key.Tonic)}."),
            (false, 6) => Hint(fast && mostlyMinor ? "Трепет" : "Грусть", $"Параллельный минор {symbol} добавляет к мажорной гамме оттенок печали."),
            (true, 1) => Hint(fast && mostlyMinor ? "Трепет" : "Печаль", $"Минорная тоника {symbol} даёт фразе опору и задумчивое звучание."),
            (true, 3) => Hint("Радость", $"Параллельный мажор {symbol} делает минорную гамму светлее."),
            (true, 4) => Hint("Тоска", $"Минорная четвёртая ступень {symbol} отдаляет фразу от тоники и подчёркивает печальный оттенок."),
            (true, 5) => Hint("Тайна", $"В минорной доминанте {symbol} нет повышенной седьмой ступени. Тяга к тонике мягче, и финал остаётся открытым."),
            (true, 6) => Hint("Тепло", $"Мажорный {symbol} делит с минорной тоникой две ноты и мягко осветляет звучание."),
            (true, 7) => Hint("Подъём", $"Мажорная седьмая ступень {symbol} подводит к параллельному мажору {key.Symbol(key.Relative.Tonic)}."),
            _ => throw new ArgumentOutOfRangeException(nameof(degree))
        };
    }

    private static bool Follows(Chord[] triads, string preset)
    {
        var shape = Presets.Find(preset).Session.Steps;
        if (triads.Length != shape.Length) return false;
        int shift = triads[0].Root - shape[0].Chord.Root;
        for (int i = 0; i < shape.Length; i++)
            if (shape[i].Chord.Triad.Transpose(shift) != triads[i]) return false;
        return true;
    }

    public static IReadOnlyList<Suggestion> Suggest(Session session)
    {
        var key = session.Key;
        var last = session.Steps.IsEmpty ? (Chord?)null : session.Steps[^1].Chord;
        var dominant = new Chord(key.Root + 7);
        var result = new List<Suggestion>(3);
        void Offer(Chord chord, string intent, string why)
        {
            if (result.Count < 3 && chord != last && !result.Any(s => s.Chord == chord))
                result.Add(new(chord, intent, why));
        }

        if (last is { } current)
        {
            if (current.Kind == ChordKind.Dominant7)
            {
                var target = (current.Root + 5) % 12;
                var resolution = Enumerable.Range(1, 7).Select(i => key.At(i))
                    .FirstOrDefault(c => c.Root == target, new Chord(target));
                Offer(resolution, "Разрешить", "Доминантсептаккорд тяготеет на кварту вверх.");
            }
            if (current.Kind is ChordKind.Sus2 or ChordKind.Sus4)
            {
                var major = new Chord(current.Root);
                Offer(key.Contains(major) ? major : new Chord(current.Root, ChordKind.Minor),
                    "Вернуть терцию", "Задержание сменится устойчивым трезвучием.");
            }
            if (current.Triad == dominant || current.Triad == new Chord(key.Root - 1, ChordKind.Diminished))
                Offer(key.Tonic, "Разрешить", "Вернитесь к тонике после неустойчивой ступени.");
            if (current.Triad == key.At(2) || current.Triad == key.At(4))
                Offer(current.Kind == ChordKind.Minor7 ? new Chord(dominant.Root, ChordKind.Dominant7) : dominant,
                    "Усилить тягу", "Доминанта подготовит возвращение к тонике.");
            if (current.Triad == key.At(6) && !key.Minor)
                Offer(key.At(4), "Смягчить", "У трезвучий на VI и IV ступенях две общие ноты.");
            if (current.Triad == dominant && !key.Minor)
                Offer(key.At(6), "Затемнить", "Прерванный оборот ведёт в минор вместо ожидаемой тоники.");
            if (current.Triad == key.Tonic)
                Offer(key.Minor ? key.At(6) : dominant, key.Minor ? "Осветлить" : "К доминанте",
                    key.Minor ? "Сохраните две ноты и перейдите в мажор." : "Пятая ступень создаёт напряжение.");
        }
        Offer(key.Tonic, last is null ? "Начать" : "К тонике", $"Задайте опору в тональности «{key.Name}».");
        Offer(key.Relative.Tonic, key.Minor ? "Осветлить" : "В минор", "У параллельных тональностей общая гамма.");
        Offer(key.At(4), "Продолжить", "Четвёртая ступень уводит от тоники к новой фразе.");
        Offer(dominant, "Добавить тягу", "Мажорная доминанта подводит к тонике.");
        Offer(key.At(2), "Сменить цвет", "Вторая ступень ведёт к доминанте.");
        return result;
    }
}
