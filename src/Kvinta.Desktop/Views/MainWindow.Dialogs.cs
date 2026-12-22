using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kvinta.Core.Composition;
using Kvinta.Core.Storage;
using Kvinta.Core.Theory;
using static Kvinta.Desktop.Controls.Ui;
using Symbol = Lucide.Avalonia.LucideIconKind;

namespace Kvinta.Desktop.Views;

public partial class MainWindow
{
    private async Task EditText(bool append = false)
    {
        var dialog = new StudioDialog(append ? "Добавить аккорды" : "Ввести последовательность", 552);
        var field = new TextBox
        {
            Text = append ? "" : Current.Sequence,
            Watermark = "C G Am F",
            FontSize = 17,
            MaxLength = 600,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 58,
            MaxHeight = 160
        };
        AutomationProperties.SetName(field, "Аккорды через пробел");
        var detect = new CheckBox { Content = "Предложить тональность по аккордам", IsChecked = !append };
        void Commit()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(field.Text)) throw new FormatException("Введите хотя бы один аккорд.");
                var text = append ? Current.Sequence + " " + field.Text : field.Text;
                var parsed = Session.Parse(text, detect.IsChecked == true ? null : Current.Key);
                _editor.Apply(Current with
                {
                    Steps = parsed.Steps,
                    Key = parsed.Key,
                    Selected = append ? Current.Steps.Length : 0
                });
                dialog.Close();
            }
            catch (Exception ex) when (IsInputError(ex)) { dialog.ShowError(ex.Message); field.Focus(); }
        }
        var commit = Button(append ? "Добавить" : "Применить", Commit, "Подтвердить  ·  Enter", "primary");
        commit.IsDefault = true;
        dialog.Compose(Column(10, Paragraph("Разделяйте аккорды пробелами. После двоеточия можно указать число долей от 1 до 8."),
            field, Paragraph("Пример — Dm7:2 G7:2 Cmaj7. Доступны m, 7, maj7, m7, dim, dim7, m7b5, sus2, sus4, add9 и aug.", 13), detect),
            commit);
        dialog.Opened += (_, _) => { field.Focus(); field.SelectAll(); };
        await dialog.ShowDialog(this);
    }

    private async Task Tempo()
    {
        var dialog = new StudioDialog("Темп", 365);
        var input = new TextBox { Text = Current.Bpm.ToString(), FontSize = 19, MaxLength = 3 };
        AutomationProperties.SetName(input, "Число ударов в минуту");
        var commit = Button("Применить", () =>
        {
            if (!int.TryParse(input.Text, out int value) || value is < Session.MinBpm or > Session.MaxBpm)
            {
                dialog.ShowError($"Введите число от {Session.MinBpm} до {Session.MaxBpm}.");
                return;
            }
            _editor.Apply(Current with { Bpm = value });
            dialog.Close();
        }, "Установить темп  ·  Enter", "primary");
        commit.IsDefault = true;
        dialog.Compose(Column(10, Paragraph($"Ударов в минуту от {Session.MinBpm} до {Session.MaxBpm}"), input), commit);
        dialog.Opened += (_, _) => { input.Focus(); input.SelectAll(); };
        await dialog.ShowDialog(this);
    }

    private async Task PickKey()
    {
        var dialog = new StudioDialog("Тональность", 532);
        var transpose = new CheckBox { Content = "Перенести аккорды вместе с тоникой", IsChecked = false };
        var body = Column(12);
        foreach (bool minor in new[] { false, true })
        {
            body.Children.Add(Text(minor ? "Минор" : "Мажор", 15, Brush("Body"), FontWeight.SemiBold));
            var grid = new UniformGrid { Columns = 6, Rows = 2 };
            foreach (var major in MusicalKey.Circle)
            {
                var key = minor ? major.Relative : major;
                var b = Button(Text(Pretty(key.ToString()), 16, Tone(key.Root), FontWeight.SemiBold), () =>
                {
                    var next = transpose.IsChecked == true ? Current.Transpose(key.Root - Current.Key.Root) : Current;
                    _editor.Apply(next with { Key = key });
                    dialog.Close();
                }, Pretty(key.Name), key == Current.Key ? "active" : "box");
                b.Margin = new Thickness(3);
                b.Height = 44;
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                if (key == Current.Key) { b.BorderThickness = new Thickness(1); b.BorderBrush = Brush("AccentInk"); }
                grid.Children.Add(b);
            }
            body.Children.Add(grid);
        }
        body.Children.Add(transpose);
        body.Children.Add(Paragraph("Смена лада меняет ступени и подсказки. При переносе сохраняются интервалы между аккордами и вид каждого аккорда.", 13));
        if (!Current.Steps.IsEmpty)
        {
            var estimated = MusicalKey.Estimate(Current.Steps.Select(s => s.Chord).ToArray());
            body.Children.Add(LabelButton(Symbol.WandSparkles, $"По аккордам — {Pretty(estimated.Name)}", () =>
            {
                _editor.Apply(Current with { Key = estimated });
                dialog.Close();
            }, "Установить предполагаемую тональность без переноса", "box"));
        }
        dialog.Compose(body);
        await dialog.ShowDialog(this);
    }

    private async Task Settings()
    {
        var dialog = new StudioDialog("Настройки", 505);
        var dark = new CheckBox { Content = "Тёмная тема", IsChecked = _preferences.Theme == Appearance.Dark };
        var degrees = new CheckBox { Content = "Ступени внутри круга", IsChecked = _preferences.ShowDegrees };
        var solfege = new CheckBox { Content = "Ноты в центре по-русски (До, Ми, Соль)", IsChecked = _preferences.Solfege };
        var preview = new CheckBox { Content = "Слушать аккорд при выборе", IsChecked = _preferences.Audition };
        var save = Button("Применить", () =>
        {
            _preferences = _preferences with
            {
                Theme = dark.IsChecked == true ? Appearance.Dark : Appearance.Light,
                ShowDegrees = degrees.IsChecked == true,
                Solfege = solfege.IsChecked == true,
                Audition = preview.IsChecked == true
            };
            SetTheme();
            Adapt(ClientSize, true);
            MoodWaves.InvalidateVisual();
            dialog.Close();
            try
            {
                Directory.CreateDirectory(_dataDirectory);
                SessionStore.SavePreferences(SettingsPath, _preferences);
            }
            catch (Exception ex) when (IsInputError(ex)) { Notify("Настройки не сохранены. " + ex.Message, true); }
        }, "Применить настройки", "primary");
        dialog.Compose(Column(8, dark, degrees, solfege, preview,
            Paragraph("При обычном запуске восстанавливается черновик. Для переноса на другой компьютер сохраните сеанс в JSON.", 13)), save);
        await dialog.ShowDialog(this);
    }

    private async Task ShowHelp()
    {
        var dialog = new StudioDialog("Как пользоваться «Квинтой»", 704, Math.Min(674, ClientSize.Height - 28));
        var body = Column(11);
        void Heading(string text) => body.Children.Add(Text(text, 17, Brush("AccentInk"), FontWeight.SemiBold));
        void RowHelp(string keys, string action) => body.Children.Add(new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("205,*"),
            Children = { Text(keys, 13, Brush("Ink"), FontWeight.SemiBold), Paragraph(action, 13).At(1) }
        });
        Heading("Кварто-квинтовый круг");
        body.Children.Add(Paragraph("По часовой стрелке тоники идут по квинтам, против часовой — по квартам. Снаружи мажор, внутри параллельный минор. У края указано число диезов или бемолей. Римские цифры обозначают ступени выбранной гаммы."));
        body.Children.Add(Paragraph("Нажмите сектор, чтобы добавить аккорд. Правый клик открывает его варианты и замену выбранного аккорда. Нажмите на центр для прослушивания."));
        body.Children.Add(Paragraph("Под кругом у каждой из семи ступеней показано возможное настроение фразы, если добавить это трезвучие в конец. Наведите мышь на ступень, чтобы прочитать пояснение. При наведении на сектор подсвечивается его ступень."));
        Heading("Редактор и звук");
        RowHelp("1–7  /  Shift + 1–7", "Добавить трезвучие или септаккорд по ступени");
        RowHelp("Стрелки и Enter", "После Tab на круге выберите сектор и добавьте аккорд");
        RowHelp("Shift+щелчок / Shift+Enter", "Послушать сектор без добавления");
        RowHelp("Пробел  /  Esc  /  L", "Играть или приостановить, остановить, включить повтор");
        RowHelp("−  /  +", "Перенести всё на один полутон вниз или вверх");
        RowHelp("Ctrl+T  /  Ctrl+B", "Выбрать тональность или установить темп");
        RowHelp("Ctrl+E  /  Ctrl+K", "Ввести аккорды текстом или открыть каталог песен");
        RowHelp("Ctrl+R", "Сравнить десять ритмов на своих аккордах. Повторное нажатие на ритм останавливает прослушивание.");
        body.Children.Add(Paragraph("Схема показывает один такт. Черточки сверху обозначают ноты аккорда, снизу — бас. Ритм меняется после нажатия «Применить». Для вальса можно задать по три доли всем аккордам. Новые аккорды с круга займут один такт."));
        RowHelp("Ctrl+M", "Сравнить настроение одной гармонии в разных исполнениях");
        RowHelp("Alt+←  /  Alt+→", "Передвинуть выбранный аккорд");
        RowHelp("Ctrl+D  /  Del  /  Ctrl+N", "Дублировать, удалить выбранный аккорд, очистить всё");
        RowHelp("Ctrl+Z  /  Ctrl+Y", "Отменить или повторить изменение");
        RowHelp("Ctrl+S  /  Ctrl+O", "Сохранить или открыть сеанс JSON");
        RowHelp("Ctrl+,  /  F1", "Настройки или справка");
        Heading("Настроение и песни");
        body.Children.Add(Paragraph("Настроение — одна из возможных трактовок. Мелодия и исполнение тоже влияют на впечатление. Наведите мышь на подсказку для пояснения. Каталог сравнивает порядок аккордов без ритма. «+2 полутона» означает, что пример из песни звучит на тон выше. Упрощения и фрагменты отмечены отдельно."));
        Heading("Командная строка");
        body.Children.Add(new SelectableTextBlock { Text = LaunchOptions.Help, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 21 });
        dialog.Compose(new ScrollViewer { Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        await dialog.ShowDialog(this);
    }
}
