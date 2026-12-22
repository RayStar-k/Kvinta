using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kvinta.Core.Composition;
using Kvinta.Core.Theory;
using Kvinta.Sound;
using static Kvinta.Desktop.Controls.Ui;
using Symbol = Lucide.Avalonia.LucideIconKind;

namespace Kvinta.Desktop.Views;

public partial class MainWindow
{
    private async Task Compare()
    {
        if (Current.Steps.IsEmpty) { Notify("Сначала выберите аккорды для сравнения."); return; }
        Stop();
        var original = Current;
        var chosen = original;
        var dialog = new StudioDialog("Как меняется настроение", 572, Math.Min(ClientSize.Height - 25, 640));
        var titleText = Text("", 19, Brush("MoodInk"), FontWeight.SemiBold);
        var explanation = Paragraph("");
        var lines = Column(10, titleText, explanation,
            Paragraph("Выберите вариант, чтобы послушать его. Состав и порядок аккордов останутся прежними.", 13));
        var accept = Button("Применить", () => dialog.Close(true), "Применить выбранное исполнение", "primary");
        accept.IsEnabled = false;
        var choices = new List<(string Title, Session Take)>
        {
            ("Ваш вариант", original),
            ("Воздушные аккорды", original with { Instrument = Instrument.Pad, Rhythm = Rhythm.Block, Bpm = 68 }),
            ("Тёплый перебор", original with { Instrument = Instrument.Guitar, Rhythm = Rhythm.Arpeggio, Bpm = 86 }),
            ("Энергичный ритм", original with { Instrument = Instrument.Electric, Rhythm = Rhythm.Pulse, Bpm = 132 })
        };
        var buttons = new List<(Button Button, Session Take, ContentControl Icon)>();
        void Mark()
        {
            var mood = Harmony.Describe(chosen);
            titleText.Text = mood.Title;
            explanation.Text = mood.Explanation + " " + mood.Performance;
            foreach (var (button, take, icon) in buttons)
            {
                bool active = chosen == take;
                button.Classes.Set("active", active);
                button.Classes.Set("box", !active);
                var stop = active && _preview;
                icon.Content = Glyph(stop ? Symbol.Square : Symbol.Play, 19, Brush(active ? "AccentInk" : "Body"));
                button.BorderBrush = active ? Brush("AccentInk") : Brushes.Transparent;
            }
            accept.IsEnabled = chosen != original;
        }

        foreach (var (title, take) in choices.DistinctBy(c => c.Take))
        {
            var icon = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Width = 24 };
            var description = $"{InstrumentName(take.Instrument)} · {take.Rhythm.Name()} · {take.Bpm} BPM";
            var row = Row(13, icon, Column(3, Text(title, 15, Brush("Ink"), FontWeight.SemiBold),
                Text(description, 13, Brush("Body"))));
            var button = Button(row, () =>
            {
                if (chosen == take && _preview) Stop();
                else
                {
                    chosen = take;
                    Audition(take, Mark);
                    if (_player.State == PlaybackState.Stopped) dialog.ShowError(NoticeText.Text ?? "Звук недоступен.");
                }
                Mark();
            }, $"Прослушать · {title} · {description}");
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Padding = new Thickness(15, 9);
            button.BorderThickness = new Thickness(1);
            buttons.Add((button, take, icon));
            lines.Children.Add(button);
        }
        Mark();
        lines.Children.Add(Paragraph("Это ориентиры. Впечатление от музыки у каждого слушателя своё.", 13));
        dialog.Compose(new ScrollViewer { Content = lines }, accept);
        bool applied = await dialog.ShowDialog<bool>(this);
        Stop();
        if (applied) _editor.Apply(chosen);
    }
}
