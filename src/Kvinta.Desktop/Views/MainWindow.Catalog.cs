using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Kvinta.Core.Catalog;
using Kvinta.Desktop.Controls;
using static Kvinta.Desktop.Controls.Ui;
using Symbol = Lucide.Avalonia.LucideIconKind;

namespace Kvinta.Desktop.Views;

public partial class MainWindow
{
    private async Task Browse(bool onlyMatches)
    {
        var dialog = new StudioDialog("Каталог песен", 690, Math.Min(ClientSize.Height - 28, 705));
        var search = new TextBox { Watermark = "Название песни, исполнитель или аккорды" };
        AutomationProperties.SetName(search, "Поиск по каталогу");
        var matches = SongCatalog.Find(Current);
        var selected = new CheckBox { Content = $"Совпадения ({matches.Count})", IsChecked = onlyMatches };
        var rows = new StackPanel { Spacing = 3 };
        var scroll = new ScrollViewer { Content = rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var body = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*"),
            RowSpacing = 11,
            Children =
            {
                new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 14,
                    Children = { search, selected.At(1) } },
                Paragraph("Выберите фрагмент, чтобы послушать гармонию, открыть разбор или взять аккорды для своей последовательности.", 13).At(0, 1),
                scroll.At(0, 2)
            }
        };
        void Filter()
        {
            rows.Children.Clear();
            var songs = selected.IsChecked == true ? matches.Select(m => m.Song) : SongCatalog.All.OrderBy(s => s.Artist);
            foreach (var song in SongCatalog.Search(search.Text, songs))
            {
                var match = matches.FirstOrDefault(m => m.Song == song);
                string info = selected.IsChecked == true ? match!.Description : Pretty(song.Chords);
                rows.Children.Add(SongButton(song, info, async () =>
                {
                    if (await ShowSong(song, match, dialog)) dialog.Close();
                }));
            }
            if (rows.Children.Count == 0) rows.Children.Add(Paragraph("Ничего не найдено. Измените запрос или снимите фильтр совпадений."));
            scroll.Offset = default;
        }
        search.TextChanged += (_, _) => Filter();
        selected.IsCheckedChanged += (_, _) => Filter();
        Filter();
        dialog.Compose(body);
        dialog.Opened += (_, _) => search.Focus();
        await dialog.ShowDialog(this);
    }

    private async Task<bool> ShowSong(Song song, SongMatch? match, Window? owner = null)
    {
        var dialog = new StudioDialog(song.Title, 542);
        var example = song.Example with { Instrument = Current.Instrument, Rhythm = Current.Rhythm, Bpm = Current.Bpm };
        var heading = Row(13, new DiscArt { Width = 47, Height = 47, Index = (SongCatalog.All.IndexOf(song) * 5 + 9) % 12 },
            Column(3, Text(song.Artist, 16, Brush("Ink"), FontWeight.SemiBold), Text(song.Part, 13, Brush("Muted"))));
        var chordText = Paragraph(Pretty(song.Chords), 22);
        chordText.FontWeight = FontWeight.SemiBold;
        chordText.Foreground = Brush("AccentInk");
        var panel = Column(12, heading, chordText);
        if (match != null)
        {
            panel.Children.Add(Paragraph($"{match.Description} · {Pretty(example.Key.Name)}", 14));
        }
        panel.Children.Add(Paragraph("Это учебная схема фрагмента. Плеер исполнит её с вашим тембром и темпом. В записи могут отличаться ритм, обращения и дополнительные ноты.", 13));
        panel.Children.Add(LabelButton(Symbol.ExternalLink, "Открыть разбор", () =>
        {
            try { Process.Start(new ProcessStartInfo(song.Source.AbsoluteUri) { UseShellExecute = true }); }
            catch (Exception ex) { dialog.ShowError("Не удалось открыть браузер. " + ex.Message); }
        }, song.Source.Host));
        bool loaded = false;
        var listen = LabelButton(Symbol.Play, "Слушать", () => { }, "Послушать аккорды из разбора", "box");
        listen.Click += (_, _) =>
        {
            if (_preview) { Stop(); return; }
            listen.Content = Row(8, Glyph(Symbol.Square), Text("Остановить"));
            Audition(example, () => listen.Content = Row(8, Glyph(Symbol.Play), Text("Слушать")));
            if (_player.State == Sound.PlaybackState.Stopped) dialog.ShowError(NoticeText.Text ?? "Звук недоступен.");
        };
        var load = Button("Взять аккорды", () =>
        {
            loaded = true;
            dialog.Close();
        }, "Открыть фрагмент в редакторе", "primary");
        dialog.Compose(panel, listen, load);
        Stop();
        await dialog.ShowDialog(owner ?? this);
        Stop();
        if (loaded) LoadExample(example);
        return loaded;
    }
}
