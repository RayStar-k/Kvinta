using Android.App;
using Android.Content;
using Android.Text;
using Android.Widget;
using Kvinta.Core.Catalog;
using Kvinta.Core.Composition;
using Kvinta.Core.Theory;
using static Kvinta.Mobile.Palette;

namespace Kvinta.Mobile;

public sealed partial class MainActivity
{
    private void Choose(string title, string[] items, Action<int> select)
    {
        new AlertDialog.Builder(this)!.SetTitle(title)!
            .SetItems(items, (_, e) => Guard(() => select(e.Which)))!
            .SetNegativeButton("Отмена", (_, _) => { })!.Show();
    }

    private void Enter(string title, string hint, string initial, Action<string> accept)
    {
        var input = new EditText(this)
        {
            Text = initial, Hint = hint,
            InputType = InputTypes.ClassText | InputTypes.TextFlagNoSuggestions | InputTypes.TextFlagMultiLine
        };
        input.SetSelectAllOnFocus(true);
        var box = Panel();
        box.SetPadding(Dp(18), 0, Dp(18), 0);
        Add(box, input);
        var dialog = new AlertDialog.Builder(this)!.SetTitle(title)!.SetView(box)!
            .SetPositiveButton("Применить", (_, _) => { })!.SetNegativeButton("Отмена", (_, _) => { })!.Show()!;
        dialog.GetButton((int)DialogButtonType.Positive)!.Click += (_, _) =>
        {
            try
            {
                accept(input.Text?.Trim() ?? "");
                dialog.Dismiss();
            }
            catch (Exception ex) { input.Error = ex.Message; }
        };
    }

    private void Menu()
    {
        Choose("Квинта", ["Новая фраза", "Ввести аккорды", "Каталог песен", "Открыть JSON",
            "Сохранить JSON", "Экспорт WAV", "Экспорт MIDI",
            _audition ? "Выключить прослушивание" : "Слушать при выборе",
            _solfege ? "Ноты буквами" : "Ноты по-русски", "Как играть"], i =>
        {
            switch (i)
            {
                case 0: _editor.Clear(); break;
                case 1: EditPhrase(); break;
                case 2: Catalog(); break;
                case 3: PickDocument(OpenSession); break;
                case 4: PickDocument(SaveSession); break;
                case 5: PickDocument(ExportWave); break;
                case 6: PickDocument(ExportMidi); break;
                case 7: _audition = !_audition; SaveSettings(); break;
                case 8: _solfege = !_solfege; SaveSettings(); Highlight(_playingStep); break;
                case 9:
                    new AlertDialog.Builder(this)!.SetTitle("Как играть")!
                        .SetMessage("Внешнее кольцо — мажор, внутреннее — минор. Нажмите сектор, чтобы добавить аккорд. " +
                            "Удерживайте его для замены, вариаций или смены тоники. В центре можно послушать аккорд.\n\n" +
                            "Семь ступеней под кругом подскажут продолжение. Удерживайте ступень, чтобы увидеть прогноз. " +
                            "Нажмите на карточку в ряду для выбора или удерживайте для редактирования.\n\n" +
                            "Кнопки − и + переносят всю фразу на полутон. Черновик сохраняется при выходе.")!
                        .SetPositiveButton("Понятно", (_, _) => { })!.Show();
                    break;
            }
        });
    }

    private void SaveSettings() => GetPreferences(FileCreationMode.Private)!.Edit()!
        .PutBoolean("audition", _audition)!.PutBoolean("solfege", _solfege)!.Apply();

    private void Examples()
    {
        Choose("Примеры", ["Новая фраза", .. Presets.All.Select(p => $"{p.Title}   ·   {p.Session.Key}")], i =>
        {
            if (i == 0) _editor.Clear();
            else _editor.Apply(Presets.All[i - 1].Session);
        });
    }

    private void EditPhrase()
    {
        Enter("Аккорды через пробел", "Dm7:2 G7:2 Cmaj7", Current.Sequence, text =>
        {
            if (text.Length == 0) { _editor.Clear(); return; }
            var parsed = Session.Parse(text);
            _editor.Apply(Current with { Steps = parsed.Steps, Key = parsed.Key, Selected = 0 });
        });
    }

    private void ChooseKey()
    {
        var keys = MusicalKey.Circle.SelectMany(k => new[] { k, k.Relative }).ToArray();
        Choose("Тональность анализа", keys.Select(k => $"{k}   ·   {k.Name}").ToArray(),
            i => _editor.Apply(Current with { Key = keys[i] }));
    }

    private void ChangeInstrument() =>
        Choose("Инструмент", Instruments, i => _editor.Apply(Current with { Instrument = (Instrument)i }));

    private void ChangeRhythm()
    {
        var rhythms = Enum.GetValues<Rhythm>();
        Choose("Ритм", rhythms.Select(r => r.Name()).ToArray(), i =>
        {
            var rhythm = rhythms[i];
            var next = Current with { Rhythm = rhythm };
            if (rhythm.BeatsPerBar() == Current.Rhythm.BeatsPerBar() || Current.Steps.IsEmpty)
                _editor.Apply(next);
            else Choose(rhythm.Name(), ["Сохранить длительности", $"По {rhythm.BeatsPerBar()} доли на аккорд"], j =>
                _editor.Apply(j == 0 ? next : next with
                {
                    Steps = [.. next.Steps.Select(step => step with { Beats = rhythm.BeatsPerBar() })]
                }));
        });
    }

    private void ChangeTempo()
    {
        var box = Panel();
        box.SetPadding(Dp(18), Dp(15), Dp(18), 0);
        var bpm = Label($"{Current.Bpm} BPM", 20, Mint, true);
        var bar = new SeekBar(this) { Max = Session.MaxBpm - Session.MinBpm, Progress = Current.Bpm - Session.MinBpm };
        bar.ProgressChanged += (_, e) => bpm.Text = $"{e.Progress + Session.MinBpm} BPM";
        Add(box, bpm);
        Add(box, bar, 56);
        new AlertDialog.Builder(this)!.SetTitle("Темп")!.SetView(box)!
            .SetPositiveButton("Применить", (_, _) => _editor.Apply(Current with { Bpm = bar.Progress + Session.MinBpm }))!
            .SetNegativeButton("Отмена", (_, _) => { })!.Show();
    }

    private void ChooseKind(Chord chord, Action<Chord> apply)
    {
        var variants = Enum.GetValues<ChordKind>().Select(kind => new Chord(chord.Root, kind)).ToArray();
        Choose("Вид аккорда", variants.Select(c => $"{Current.Key.Symbol(c)}   ·   {c.Description}").ToArray(),
            i => apply(variants[i]));
    }

    private void DegreeMenu(int degree)
    {
        var key = Current.Key;
        var chord = key.At(degree);
        var seventh = key.At(degree, true);
        var forecast = Harmony.Preview(Current, chord);
        new AlertDialog.Builder(this)!.SetTitle($"{key.Degree(chord)}   ·   {key.Symbol(chord)}")!
            .SetMessage(forecast == null ? "В ряду уже 32 аккорда." : $"{forecast.Title}\n\n{forecast.Explanation}")!
            .SetPositiveButton($"+ {key.Symbol(chord)}", (_, _) => Append(chord))!
            .SetNegativeButton($"+ {key.Symbol(seventh)}", (_, _) => Append(seventh))!
            .SetNeutralButton("Слушать", (_, _) => Audition(chord))!.Show();
    }

    private void ChordMenu(Chord chord)
    {
        string symbol = Current.Key.Symbol(chord);
        var options = new List<string> { "Слушать", $"Добавить {symbol}", "Добавить вариант", "Сделать тоникой" };
        if (Current.Selected >= 0) options.Add($"Заменить шаг {Current.Selected + 1}");
        Choose(symbol, options.ToArray(), i =>
        {
            switch (i)
            {
                case 0: Audition(chord); break;
                case 1: Append(chord); break;
                case 2: ChooseKind(chord, Append); break;
                case 3: _editor.Apply(Current with { Key = new MusicalKey(chord.Root, chord.Triad.Kind == ChordKind.Minor) }); break;
                case 4: _editor.Replace(Current.Selected, Current.Steps[Current.Selected] with { Chord = chord }); break;
            }
        });
    }

    private void StepMenu(int index)
    {
        var s = Current;
        if (index < 0 || index >= s.Steps.Length) return;
        var step = s.Steps[index];
        var actions = new List<(string Title, Action Run)>
        {
            ("Вид аккорда", () => ChooseKind(step.Chord, chord =>
            {
                _editor.Replace(index, step with { Chord = chord });
                if (_audition) Audition(chord);
            })),
            ($"Длительность  ·  {step.Beats}", () => Choose("Число долей",
                Enumerable.Range(1, Step.MaxBeats).Select(b => b.ToString()).ToArray(),
                i => _editor.Replace(index, step with { Beats = i + 1 })))
        };
        if (index > 0) actions.Add(("Сдвинуть влево", () => _editor.Move(index, index - 1)));
        if (index + 1 < s.Steps.Length) actions.Add(("Сдвинуть вправо", () => _editor.Move(index, index + 1)));
        if (s.Steps.Length < Session.MaxSteps) actions.Add(("Дублировать", () => _editor.Duplicate(index)));
        actions.Add(("Удалить", () => _editor.Remove(index)));
        Choose($"Шаг {index + 1}   ·   {s.Key.Symbol(step.Chord)}", actions.Select(a => a.Title).ToArray(),
            i => actions[i].Run());
    }

    private void Catalog()
    {
        var panel = Panel();
        panel.SetPadding(Dp(12), Dp(6), Dp(12), 0);
        var query = new EditText(this) { Hint = "Песня, исполнитель или аккорды" };
        query.SetSingleLine();
        var list = new ListView(this);
        Add(panel, query);
        Add(panel, list, 360);
        var dialog = new AlertDialog.Builder(this)!.SetTitle("Каталог песен")!.SetView(panel)!
            .SetNegativeButton("Закрыть", (_, _) => { })!.Show()!;
        Song[] songs = [];
        void Search()
        {
            songs = SongCatalog.Search(query.Text).ToArray();
            list.Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleListItem1,
                songs.Select(song => $"{song.Artist} — {song.Title}  ·  {song.Part}").ToArray());
        }
        list.ItemClick += (_, e) =>
        {
            if (e.Position < 0 || e.Position >= songs.Length) return;
            dialog.Dismiss();
            SongInfo(songs[e.Position]);
        };
        query.TextChanged += (_, _) => Search();
        Search();
    }

    private void SongInfo(Song song)
    {
        var example = song.Example with { Instrument = Current.Instrument, Rhythm = Current.Rhythm, Bpm = Current.Bpm };
        new AlertDialog.Builder(this)!.SetTitle(song.Title)!
            .SetMessage($"{song.Artist} · {song.Part}\n\n{song.Chords}")!
            .SetPositiveButton("Взять", (_, _) =>
            {
                _editor.Apply(example);
                _scroll.SmoothScrollTo(0, 0);
            })!
            .SetNegativeButton("Слушать", (_, _) => StartMusic(example, true))!
            .SetNeutralButton("Разбор", (_, _) => Guard(() =>
                StartActivity(new Intent(Intent.ActionView, Android.Net.Uri.Parse(song.Source.AbsoluteUri)))))!.Show();
    }
}
