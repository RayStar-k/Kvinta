using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Kvinta.Core.Composition;
using Kvinta.Desktop.Controls;
using Kvinta.Sound;
using static Kvinta.Desktop.Controls.Ui;
using Symbol = Lucide.Avalonia.LucideIconKind;

namespace Kvinta.Desktop.Views;

public partial class MainWindow
{
    private async Task ChooseRhythm()
    {
        bool resume = _player.State == PlaybackState.Playing && !_preview;
        Stop();
        var original = Current;
        var chosen = original.Rhythm;
        bool compact = ClientSize.Height < 665;
        var dialog = new StudioDialog("Сравнить ритмы", 712, Math.Min(ClientSize.Height - 24, 620))
        {
            MinWidth = 592
        };
        var accept = Button("Применить", () => dialog.Close(true), "Применить выбранный ритм", "primary");
        var threeBeats = new CheckBox { Content = "По три доли на каждый аккорд" };
        var title = Text("", 15, Brush("MoodInk"), FontWeight.SemiBold);
        var explanation = Paragraph("", 13);
        var strokes = Text("", 16, Brush("Ink"), FontWeight.Medium);
        var guide = Row(20, strokes, Text("↓ вниз    ↑ вверх    · пропуск", 12, Brush("Muted")));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 10, RowSpacing = compact ? 5 : 8 };
        var choices = new Dictionary<Rhythm, (Button Button, ContentControl Icon, RhythmStrip Strip)>();

        Session Selection()
        {
            var take = original with { Rhythm = chosen };
            if (chosen == Rhythm.Waltz && threeBeats.IsChecked == true)
                take = take with { Steps = [.. original.Steps.Select(step => step with { Beats = 3 })] };
            return take;
        }

        void Mark()
        {
            title.Text = $"{chosen.Name()}   ·   {chosen.BeatsPerBar()}/4";
            explanation.Text = chosen.Description();
            strokes.Text = RhythmPatterns.StrumGuide(chosen);
            guide.IsVisible = strokes.Text != null;
            threeBeats.IsVisible = chosen == Rhythm.Waltz && original.Steps.Any(s => s.Beats != 3);
            accept.IsEnabled = Selection() != original;
            foreach (var (rhythm, (button, icon, strip)) in choices)
            {
                bool selected = rhythm == chosen;
                button.Classes.Set("active", selected);
                button.Classes.Set("box", !selected);
                button.BorderBrush = selected ? Brush("AccentInk") : Brushes.Transparent;
                icon.Content = Glyph(selected && _preview ? Symbol.Square : Symbol.Play, 16, Brush(selected ? "AccentInk" : "Body"));
                if (!selected || !_preview) strip.ShowBeat(null);
            }
        }

        void Listen()
        {
            var take = Selection();
            if (take.Steps.IsEmpty)
                take = take with { Steps = [new Step(take.Key.Tonic, chosen.BeatsPerBar())], Selected = 0 };
            Audition(take, Mark);
            if (_player.State == PlaybackState.Stopped) dialog.ShowError(NoticeText.Text ?? "Звук недоступен.");
            Mark();
        }

        foreach (var rhythm in Enum.GetValues<Rhythm>())
        {
            var icon = new ContentControl { Width = 18, VerticalAlignment = VerticalAlignment.Center };
            var strip = new RhythmStrip(original, rhythm);
            var content = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,104,*"),
                ColumnSpacing = 10,
                Children = { icon, Text(rhythm.Name(), 14, Brush("Ink"), FontWeight.SemiBold).At(1), strip.At(2) }
            };
            var button = Button(content, () =>
            {
                if (chosen == rhythm && _preview) Stop();
                else
                {
                    chosen = rhythm;
                    Listen();
                }
            }, $"Прослушать · {rhythm.Name()}  ·  {rhythm.BeatsPerBar()}/4");
            button.Height = compact ? 43 : 56;
            button.Padding = new Thickness(12, 0);
            button.BorderThickness = new Thickness(1);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            int index = choices.Count;
            if (index % 2 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.Children.Add(button.At(index % 2, index / 2));
            choices.Add(rhythm, (button, icon, strip));
        }

        var sequence = original.Steps.IsEmpty ? $"Для примера прозвучит {original.Key.Symbol(original.Key.Tonic)}"
            : string.Join("  →  ", original.Steps.Select(s => original.Key.Symbol(s.Chord)));
        var chords = Text(Pretty(sequence), 14, Brush("Body"), FontWeight.Medium);
        chords.TextTrimming = TextTrimming.CharacterEllipsis;
        var context = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 14,
            Children = { chords, Text($"{InstrumentName(original.Instrument)}  ·  {original.Bpm} BPM", 13, Brush("Muted")).At(1) }
        };
        static Border Swatch(string ink) => new()
        {
            Width = 15,
            Height = 5,
            CornerRadius = new CornerRadius(2),
            Background = Brush(ink)
        };
        var legend = Row(13, Row(6, Swatch("AccentInk"), Text("Ноты аккорда", 12, Brush("Body"))),
            Row(6, Swatch("MoodInk"), Text("Бас", 12, Brush("Body"))));
        var caption = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Children = { title, legend.At(1) }
        };
        var details = new Border
        {
            Background = Brush("Mood"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, compact ? 7 : 12),
            Child = Column(4, caption, explanation, guide, threeBeats)
        };
        var body = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            RowSpacing = compact ? 8 : 13,
            Children = { context, new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }.At(0, 1), details.At(0, 2) }
        };
        threeBeats.IsCheckedChanged += (_, _) => Listen();
        dialog.Compose(body, accept);
        Mark();
        void FollowBeat(object? sender, EventArgs args)
        {
            if (_preview) choices[chosen].Strip.ShowBeat(_player.Elapsed.TotalSeconds * original.Bpm / 60);
        }
        _audioTimer.Tick += FollowBeat;
        bool applied;
        try { applied = await dialog.ShowDialog<bool>(this); }
        finally
        {
            _audioTimer.Tick -= FollowBeat;
            Stop();
        }
        if (applied) _editor.Apply(Selection());
        if (resume) PlayPause();
    }
}
