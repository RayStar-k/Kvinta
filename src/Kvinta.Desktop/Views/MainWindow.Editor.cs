using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Kvinta.Core.Catalog;
using Kvinta.Core.Composition;
using Kvinta.Core.Theory;
using Kvinta.Desktop.Controls;
using Kvinta.Sound;
using static Kvinta.Desktop.Controls.Ui;
using Symbol = Lucide.Avalonia.LucideIconKind;

namespace Kvinta.Desktop.Views;

public partial class MainWindow
{
    private readonly List<Button> _cards = [];
    private readonly List<TextBlock> _positions = [];

    private void BuildWheel()
    {
        var key = Current.Key;
        var selected = Current.Selected < 0 ? key.Tonic : Current.Steps[Current.Selected].Chord;
        KeyBar.Children.Clear();
        KeyBar.Children.Add(IconButton(Symbol.Minus, () => Transpose(-1), "На полтона ниже  ·  −", 16));
        var keyButton = Button(Row(8, Text(Pretty(key.Name), 14, Brush("Ink"), FontWeight.SemiBold),
                Glyph(Symbol.ChevronDown, 15)), async () => await PickKey(), "Тональность и лад  ·  Ctrl+T");
        keyButton.Padding = new Thickness(4, 0);
        KeyBar.Children.Add(keyButton);
        KeyBar.Children.Add(IconButton(Symbol.Plus, () => Transpose(1), "На полтона выше  ·  +", 16));

        ScaleButtons.Children.Clear();
        ScaleButtons.ColumnSpacing = _narrow ? 4 : 7;
        for (int i = 1; i <= 7; i++)
            ScaleButtons.Children.Add(DegreeButton(i).At(i - 1));
        Wheel.ShowChord(key, selected, _preferences);
    }

    private Button DegreeButton(int number)
    {
        var key = Current.Key;
        var chord = key.At(number);
        var symbol = Pretty(key.Symbol(chord));
        var forecast = Harmony.Preview(Current, chord);
        var note = Text(symbol, _short ? 15 : 17, Tone(chord.Root), FontWeight.SemiBold);
        var degree = Text(key.Degree(chord), 12, Brush("Muted"), FontWeight.Medium);
        var mood = Text(forecast?.Title.Replace(' ', '\n') ?? "—", _narrow ? 11.5 : 12.5, Brush("Body"));
        mood.TextAlignment = TextAlignment.Center;
        var content = Column(2, Fit(Row(5, degree, note), _short ? 18 : 21), Fit(mood, _short ? 26 : 30));

        var heading = $"{degree.Text}  ·  {symbol}  —  {forecast?.Title ?? "Ряд заполнен"}";
        var reason = forecast?.Explanation ?? $"Уже {Session.MaxSteps} аккорда. Удалите шаг или замените выбранный правым кликом.";
        var keys = $"{number} — {symbol}     Shift+{number} — {Pretty(key.Symbol(key.At(number, true)))}";
        var hint = forecast == null ? $"{heading}\n{reason}" : $"Добавить {symbol}  ·  {heading}\n{reason}\n{keys}";
        var button = Button(content, () => Add(chord), hint, "box");
        button.Height = _short ? 54 : 64;
        button.Padding = new Thickness(_narrow ? 2 : 3, 0);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.ContextRequested += (_, e) => { ShowVariations(chord); e.Handled = true; };

        var tip = Column(5, Text(heading, 14, Brush("Ink"), FontWeight.SemiBold), Paragraph(Pretty(reason), 13));
        if (forecast != null) tip.Children.Add(Text(keys, 12, Brush("Muted")));
        tip.MaxWidth = 310;
        tip.Margin = new Thickness(5, 3);
        ToolTip.SetTip(button, tip);
        ToolTip.SetPlacement(button, PlacementMode.Top);
        ToolTip.SetVerticalOffset(button, -6);
        ToolTip.SetShowDelay(button, 350);
        return button;

        static Viewbox Fit(Control content, double height) => new()
        {
            Child = content,
            Height = height,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Center
        };
    }

    private void ShowWheelForecast(Chord? chord)
    {
        var key = Current.Key;
        for (int i = 0; i < ScaleButtons.Children.Count; i++)
            ScaleButtons.Children[i].Classes.Set("active", key.At(i + 1) == chord);

        string hint = "Выберите ступень по настроению. Правый клик — варианты.";
        if (Current.Steps.Length >= Session.MaxSteps)
            hint = "Ряд заполнен. Правый клик — замена выбранного аккорда.";
        else if (chord is { } next && Harmony.Preview(Current, next) is { } mood)
            hint = $"Если добавить {Pretty(key.Symbol(next))}  —  {mood.Title}";
        WheelHint.Text = hint;
        AutomationProperties.SetHelpText(Wheel, $"{hint} Стрелки выбирают аккорд, Enter добавляет, Shift+Enter проигрывает.");
    }

    private void ShowVariations(Chord chord)
    {
        var menu = new MenuFlyout { Placement = PlacementMode.Pointer };
        menu.Items.Add(MenuItem($"Послушать {Current.Key.Symbol(chord)}", () => Preview(chord), Symbol.Volume2));
        if (Current.Selected >= 0)
            menu.Items.Add(MenuItem("Заменить выбранный", () => ReplaceChord(chord), Symbol.RefreshCw));
        if (chord.Kind is ChordKind.Major or ChordKind.Minor)
            menu.Items.Add(MenuItem($"Сделать тоникой {chord}", () =>
                _editor.Apply(Current with { Key = new MusicalKey(chord.Root, chord.Kind == ChordKind.Minor) }),
                Symbol.LocateFixed));
        menu.Items.Add(new Separator());
        AddVariations(menu, chord, Add);
        menu.ShowAt(Wheel);
    }

    private void AddVariations(MenuFlyout menu, Chord chord, Action<Chord> choose)
    {
        foreach (var kind in Enum.GetValues<ChordKind>())
        {
            var variant = new Chord(chord.Root, kind);
            var name = Pretty(Current.Key.Symbol(variant));
            menu.Items.Add(MenuItem($"{name}     {variant.Description}", () => choose(variant)));
        }
    }

    private void ReplaceChord(Chord chord)
    {
        int i = Current.Selected;
        if (i < 0) return;
        _editor.Replace(i, Current.Steps[i] with { Chord = chord });
        if (_preferences.Audition) Preview(chord);
    }

    private void BuildSequence()
    {
        var session = Current;
        var key = session.Key;
        int n = session.Steps.Length;
        int index = session.Selected;
        HistoryBar.Children.Clear();
        var undo = IconButton(Symbol.Undo2, _editor.Undo, "Отменить  ·  Ctrl+Z");
        var redo = IconButton(Symbol.Redo2, _editor.Redo, "Повторить  ·  Ctrl+Y");
        undo.IsEnabled = _editor.CanUndo;
        redo.IsEnabled = _editor.CanRedo;
        HistoryBar.Children.Add(undo);
        HistoryBar.Children.Add(redo);
        HistoryBar.Children.Add(Divider());
        HistoryBar.Children.Add(IconButton(Symbol.Keyboard, async () => await EditText(), "Ввести аккорды текстом  ·  Ctrl+E", 20));
        var clear = IconButton(Symbol.Eraser, _editor.Clear, "Очистить последовательность  ·  Ctrl+N", 19);
        clear.IsEnabled = n > 0;
        HistoryBar.Children.Add(clear);

        StepButtons.Children.Clear();
        AddBar.Children.Clear();
        _cards.Clear();
        _positions.Clear();
        for (int i = 0; i < n; i++)
        {
            int position = i;
            var step = session.Steps[i];
            var chord = step.Chord;
            string name = Pretty(key.Symbol(chord));
            var label = Text(name, name.Length > 4 ? _narrow ? 15 : 18 : _short ? 22 : 25, Tone(chord.Root), FontWeight.SemiBold);
            var degree = Text(Pretty(key.Degree(chord)), 13, Brush("Body"), FontWeight.Medium);
            var number = Text($"{i + 1:00}", 11.5, Brush("Muted"), FontWeight.Medium);
            degree.HorizontalAlignment = HorizontalAlignment.Right;
            var top = new Grid { Children = { number, degree } };
            var beats = Row(3);
            for (int b = 0; b < step.Beats; b++)
                beats.Children.Add(new Border
                {
                    Width = step.Beats <= 4 ? 10 : 5,
                    Height = 3,
                    CornerRadius = new CornerRadius(1.5),
                    Background = Hue(chord.Root, Dark ? .7 : 1)
                });
            var content = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,*,Auto"),
                Children = { top, label.At(0, 1), beats.At(0, 2) }
            };
            var card = Button(content, () => Select(position),
                $"Шаг {i + 1} · {name} · {string.Join(" ", key.Notes(chord))}\nПравая кнопка — действия с аккордом");
            card.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            card.VerticalContentAlignment = VerticalAlignment.Stretch;
            card.CornerRadius = new CornerRadius(11);
            card.Height = _short ? 78 : 92;
            card.Padding = new Thickness(_narrow ? 9 : 13, _short ? 7 : 9, _narrow ? 9 : 13, _short ? 9 : 12);
            card.ContextRequested += (_, e) =>
            {
                e.Handled = true;
                var flyout = new MenuFlyout { Placement = PlacementMode.Pointer };
                flyout.Items.Add(MenuItem("Послушать", () => Preview(chord), Symbol.Volume2));
                flyout.Items.Add(MenuItem("Дублировать", () => Duplicate(position), Symbol.Copy));
                flyout.Items.Add(MenuItem("Удалить", () => _editor.Remove(position), Symbol.Trash));
                flyout.ShowAt(card);
            };
            _cards.Add(card);
            _positions.Add(number);
            StepButtons.Children.Add(card);
        }
        if (n == 0)
        {
            var empty = Button(Row(10, Glyph(Symbol.SquarePen), Text("Введите аккорды или выберите их на круге")),
                async () => await EditText(), "Ввести аккорды", "box");
            empty.Height = _short ? 78 : 92;
            StepButtons.Children.Add(empty);
        }
        var plus = IconButton(Symbol.Plus, async () => await EditText(append: true), "Добавить аккорды текстом", 24);
        plus.Width = _narrow ? 48 : 62;
        plus.Height = _short ? 78 : 92;
        plus.CornerRadius = new CornerRadius(11);
        plus.BorderBrush = Brush("Edge");
        plus.BorderThickness = new Thickness(1);
        plus.IsEnabled = n < Session.MaxSteps;
        AddBar.Children.Add(plus);
        SizeCards();
        StepInfo.Children.Clear();
        StepActions.Children.Clear();
        if (index >= 0)
        {
            var step = session.Steps[index];
            var chord = step.Chord;
            var label = chord.Kind is ChordKind.Major or ChordKind.Minor ? chord.Description : Pretty(key.Symbol(chord));
            var kind = Button(Row(7, Text(label, 13), Glyph(Symbol.ChevronDown, 14)),
                () => { }, "Изменить вид аккорда", "box");
            var menu = new MenuFlyout();
            AddVariations(menu, chord, ReplaceChord);
            kind.Flyout = menu;
            StepInfo.Children.Add(kind);
            var duration = Button(Row(7, Glyph(Symbol.Metronome, 15), Text(BeatsLabel(step.Beats), 13),
                Glyph(Symbol.ChevronDown, 14)), () => { }, "Длительность в четвертях", "box");
            var lengths = new MenuFlyout();
            for (int i = 1; i <= Step.MaxBeats; i++)
            {
                int beats = i;
                lengths.Items.Add(MenuItem(BeatsLabel(i), () => _editor.Replace(index, step with { Beats = beats })));
            }
            duration.Flyout = lengths;
            StepInfo.Children.Add(duration);

            var previous = IconButton(Symbol.ArrowLeft, () => _editor.Move(index, index - 1), "Сдвинуть влево  ·  Alt+←", 17);
            var next = IconButton(Symbol.ArrowRight, () => _editor.Move(index, index + 1), "Сдвинуть вправо  ·  Alt+→", 17);
            previous.IsEnabled = index > 0;
            next.IsEnabled = index + 1 < n;
            StepActions.Children.Add(previous);
            StepActions.Children.Add(next);
            StepActions.Children.Add(IconButton(Symbol.Copy, () => Duplicate(index), "Дублировать  ·  Ctrl+D", 17));
            StepActions.Children.Add(IconButton(Symbol.Trash, () => _editor.Remove(index), "Удалить  ·  Del", 17));
        }
        else
            StepInfo.Children.Add(Text("Цифры 1–7 добавляют аккорды по ступеням", 13, Brush("Muted")));
        StepEditor.MinHeight = 36;
        if (index >= 0) ScrollToStep(index);
    }

    private static string BeatsLabel(int beats) => beats switch
    {
        1 => "1 доля",
        <= 4 => $"{beats} доли",
        _ => $"{beats} долей"
    };

    private void SizeCards()
    {
        if (StripScroll.Bounds.Width <= 0) return;
        int columns = Math.Clamp((int)(StripScroll.Bounds.Width / 112), 4, 8);
        if (_cards.Count <= 4) columns = 4;
        double width = Math.Floor((StripScroll.Bounds.Width - StepButtons.Spacing * (columns - 1)) / columns);
        foreach (var card in _cards) card.Width = Math.Max(86, width);
        if (_cards.Count == 0 && StepButtons.Children.FirstOrDefault() is Button empty)
            empty.Width = StripScroll.Bounds.Width;
    }

    private void ScrollToStep(int index)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (index < 0 || index >= _cards.Count) return;
            var card = _cards[index].Bounds;
            double offset = StripScroll.Offset.X;
            if (card.Left < offset) offset = card.Left;
            if (card.Right > offset + StripScroll.Viewport.Width) offset = card.Right - StripScroll.Viewport.Width;
            StripScroll.Offset = new Vector(Math.Max(0, offset), 0);
        }, DispatcherPriority.Loaded);
    }

    private void Select(int index)
    {
        if (index < 0 || index >= Current.Steps.Length) return;
        _editor.Select(index);
        if (_preferences.Audition) Preview(Current.Steps[index].Chord);
    }

    private void Duplicate(int index)
    {
        if (HasRoom()) _editor.Duplicate(index);
    }

    private void MarkPlaying()
    {
        bool running = _player.State != PlaybackState.Stopped && !_preview;
        int selected = running ? _player.Step : Current.Selected;
        if (running && selected >= 0) ScrollToStep(selected);
        for (int i = 0; i < _cards.Count; i++)
        {
            int root = Current.Steps[i].Chord.Root;
            bool active = i == selected;
            var card = _cards[i];
            card.Background = Hue(root, active ? Dark ? .18 : .35 : Dark ? .09 : .16);
            card.BorderBrush = active ? Tone(root) : Hue(root, Dark ? .22 : .64);
            card.BorderThickness = new Thickness(active ? 2 : 1);
            _positions[i].Text = active && running ? "▶" : $"{i + 1:00}";
            _positions[i].Foreground = active ? Tone(root) : Brush("Muted");
        }
        Wheel.IndicatePlayback(running && selected >= 0 ? Current.Steps[selected].Chord : PreviewChord);
    }

    private void BuildAnalysis()
    {
        var key = Current.Key;
        Suggestions.Children.Clear();
        int column = 0;
        foreach (var item in Harmony.Suggest(Current))
        {
            string name = Pretty(key.Symbol(item.Chord));
            var note = Text(name, 16, Tone(item.Chord.Root), FontWeight.Bold);
            var intent = Text(item.Intent, _narrow ? 11.5 : 12.5, Brush("Body"));
            var add = Glyph(Symbol.Plus, 14, Brush("Muted"));
            var content = _narrow ? Row(6, note, intent) : Row(8, note, intent, add);
            var button = Button(content, () => Add(item.Chord),
                $"Добавить {name}. {item.Reason}", "box");
            button.Height = _short ? 39 : 44;
            button.Padding = new Thickness(4, 0);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            Suggestions.Children.Add(button.At(column++));
        }

        var mood = Harmony.Describe(Current);
        MoodTitle.Text = mood.Title;
        MoodText.Text = mood.Explanation;
        MoodActions.Children.Clear();
        if (!Current.Steps.IsEmpty)
        {
            var compare = Button(Row(5, Text("Сравнить", 12.5, Brush("MoodInk"), FontWeight.Medium),
                Glyph(Symbol.ArrowUpRight, 15, Brush("MoodInk"))), async () => await Compare(),
                "Сравнить настроение в разных исполнениях  ·  Ctrl+M");
            compare.MinHeight = 29;
            compare.Padding = new Thickness(6, 3);
            MoodActions.Children.Add(compare);
        }
        ToolTip.SetTip(MoodPanel, mood.Performance + " Впечатление зависит также от мелодии и исполнения.");
        MoodWaves.SetSeed(Current.Steps.Sum(s => s.Chord.Root));
        var matches = SongCatalog.Find(Current);
        SongRows.Children.Clear();
        ShowAllBar.Children.Clear();
        MatchCount.Text = matches.Count > 0 ? matches.Count.ToString() : "";
        var all = Button(Row(6, Text(matches.Count == 0 ? "Каталог" : "Все совпадения", 13, Brush("AccentInk")),
            Glyph(Symbol.ArrowRight, 15, Brush("AccentInk"))), async () => await Browse(matches.Count > 0), "Посмотреть в каталоге");
        all.Padding = new Thickness(7, 0);
        ShowAllBar.Children.Add(all);
        foreach (var match in matches.Take(_short ? 2 : 3))
        {
            var row = SongButton(match.Song, match.Description, async () => await ShowSong(match.Song, match));
            SongRows.Children.Add(row);
        }
        if (matches.Count == 0)
            SongRows.Children.Add(Paragraph(Current.Steps.Length < 2
                ? "Добавьте хотя бы два аккорда для поиска по каталогу."
                : "В каталоге пока нет такой последовательности. Откройте его, чтобы попробовать другие ходы."));
    }

    private Button SongButton(Song song, string detail, Action click)
    {
        int index = SongCatalog.All.IndexOf(song);
        var icon = new DiscArt { Width = 37, Height = 37, Index = (index * 5 + 9) % 12 };
        var title = Text(song.Title, 14, Brush("Ink"), FontWeight.SemiBold);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var subtitle = Text(song.Artist + "  ·  " + song.Part, 12.5, Brush("Muted"));
        subtitle.TextTrimming = TextTrimming.CharacterEllipsis;
        var info = Text(detail, 12.5, Brush("Body"));
        info.TextTrimming = TextTrimming.CharacterEllipsis;
        info.MaxWidth = _narrow ? 122 : 190;
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"),
            ColumnSpacing = 12,
            Children = { icon, Column(2, title, subtitle).At(1), info.At(2), Glyph(Symbol.ChevronRight, 16, Brush("Muted")).At(3) }
        };
        var button = Button(grid, click, $"{song.Artist} — {song.Title} · {song.Part}\n{song.Chords}");
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Padding = new Thickness(4, _short ? 4 : 6, 8, _short ? 4 : 6);
        return button;
    }
}
