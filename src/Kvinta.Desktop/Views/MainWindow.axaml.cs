using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Kvinta.Core.Composition;
using Kvinta.Core.Storage;
using Kvinta.Core.Theory;
using Kvinta.Desktop.Controls;
using Kvinta.Sound;
using static Kvinta.Desktop.Controls.Ui;
using Symbol = Lucide.Avalonia.LucideIconKind;

namespace Kvinta.Desktop.Views;

public partial class MainWindow : Window
{
    private readonly string _dataDirectory;
    private readonly Editor _editor;
    private readonly Playback _player;
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly DispatcherTimer _audioTimer = new() { Interval = TimeSpan.FromMilliseconds(24) };
    private Preferences _preferences = new();
    private bool _narrow, _short;
    private string? _fileName;
    private Session _shown = Session.Empty;
    private Session Current => _editor.Current;
    internal Editor Document => _editor;
    private string SettingsPath => Path.Combine(_dataDirectory, "preferences.json");
    private string DraftPath => Path.Combine(_dataDirectory, "draft.json");

    public MainWindow() : this([]) { }
    public MainWindow(string[] args) : this(args, Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify), "Kvinta"), null)
    { }

    internal MainWindow(string[] args, string directory, IAudioOutput? output)
    {
        InitializeComponent();
        _dataDirectory = directory;
        _player = new Playback(output);
        string? warning = null;
        bool help = args.Any(a => a is "--help" or "-h");
        if (help) args = args.Where(a => a is not "--help" and not "-h").ToArray();
        try { _preferences = SessionStore.LoadPreferences(SettingsPath); }
        catch (Exception ex) when (IsInputError(ex)) { warning = "Настройки не прочитаны. " + ex.Message; }
        SetTheme();
        Session initial;
        try
        {
            var options = LaunchOptions.Parse(args, desktop: true);
            initial = args.Length == 0 && File.Exists(DraftPath) ? SessionStore.Load(DraftPath) : options.Session;
            _fileName = options.StatePath;
        }
        catch (Exception ex) when (IsInputError(ex))
        {
            initial = Presets.All[0].Session;
            warning = "Открыт пример. " + ex.Message;
        }
        _editor = new Editor(initial);
        _editor.Changed += (_, _) => DocumentChanged();

        Wheel.Picked += chord => Add(chord);
        Wheel.Auditioned += chord => Preview(chord);
        Wheel.VariationsRequested += ShowVariations;
        Wheel.TargetChanged += ShowWheelForecast;
        StripScroll.SizeChanged += (_, _) => SizeCards();
        StripScroll.PointerWheelChanged += (_, e) =>
        {
            if (StripScroll.ScrollBarMaximum.X <= 0) return;
            StripScroll.Offset = new Vector(StripScroll.Offset.X - e.Delta.Y * 105, 0);
            e.Handled = true;
        };
        _noticeTimer.Tick += (_, _) => { _noticeTimer.Stop(); Notice.IsVisible = false; };
        _audioTimer.Tick += (_, _) => UpdateSound();
        AddHandler(KeyDownEvent, HandleKeys, RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        SizeChanged += (_, e) => Adapt(e.NewSize);
        Opened += async (_, _) =>
        {
            if (Screens.ScreenFromWindow(this) is { } display)
            {
                var area = display.WorkingArea;
                var scale = display.Scaling;
                double width = Math.Max(MinWidth, Math.Min(Width, area.Width / scale - 32));
                double height = Math.Max(MinHeight, Math.Min(Height, area.Height / scale - 62));
                if (width != Width || height != Height)
                {
                    // CenterScreen ran with the design size. Recenter after fitting a laptop display.
                    Width = width;
                    Height = height;
                    Position = new PixelPoint(area.X + Math.Max(0, (int)((area.Width - width * scale) / 2)),
                        area.Y + Math.Max(0, (int)((area.Height - height * scale) / 2)));
                }
            }
            if (warning != null) Notify(warning, true);
            if (help) await ShowHelp();
        };
        Closing += (_, e) =>
        {
            if (!_exporting) return;
            e.Cancel = true;
            Notify("Дождитесь сохранения файла перед закрытием окна.");
        };
        Closed += (_, _) =>
        {
            _noticeTimer.Stop();
            _audioTimer.Stop();
            _player.Dispose();
            try
            {
                Directory.CreateDirectory(_dataDirectory);
                SessionStore.SavePreferences(SettingsPath, _preferences);
                if (args.Length == 0 || Current != initial) SessionStore.Save(DraftPath, Current);
            }
            catch (Exception ex) when (IsInputError(ex)) { System.Diagnostics.Trace.WriteLine(ex.Message); }
        };
        Adapt(new Size(Width, Height), true);
    }

    private static bool IsInputError(Exception ex) => ex is IOException or UnauthorizedAccessException
        or ArgumentException or FormatException or NotSupportedException or InvalidOperationException;

    private void SetTheme() => Application.Current!.RequestedThemeVariant =
        _preferences.Theme == Appearance.Dark ? ThemeVariant.Dark : ThemeVariant.Light;

    private void Notify(string message, bool error = false)
    {
        NoticeText.Text = message;
        NoticeText.Foreground = Brush(error ? "Danger" : "Ink");
        Notice.IsVisible = true;
        _noticeTimer.Stop();
        _noticeTimer.Start();
    }

    private void Adapt(Size size, bool force = false)
    {
        if (size.Width < 1 || size.Height < 1) return;
        bool narrow = size.Width < 1120, compact = size.Height < 790;
        if (!force && _narrow == narrow && _short == compact) return;
        _narrow = narrow;
        _short = compact;
        double horizontal = narrow ? 17 : 30;
        double top = compact ? 12 : 21;
        Header.Height = compact ? 57 : 68;
        Header.Padding = new Thickness(horizontal - 2, 0);
        WheelPanel.Margin = new Thickness(horizontal, top, horizontal, compact ? 13 : 22);
        EditorPanel.Margin = new Thickness(horizontal, top, horizontal, compact ? 10 : 17);
        Workspace.ColumnDefinitions[0].Width = new GridLength(narrow ? .94 : 1, GridUnitType.Star);
        WheelHeading.FontSize = narrow ? 16 : 20;
        SequenceTitle.FontSize = narrow ? 17 : 20;
        WheelHint.IsVisible = !compact;
        Transport.Height = compact ? 76 : 94;
        PlayerLayout.Margin = new Thickness(horizontal, 0);
        SequenceLine.Margin = new Thickness(0, compact ? 9 : 14, 0, 0);
        StepEditor.Margin = new Thickness(0, compact ? 5 : 10, 0, 0);
        IdeasLine.Margin = new Thickness(0, compact ? 10 : 20, 0, 0);
        MoodPanel.Margin = new Thickness(0, compact ? 12 : 22, 0, 0);
        MoodWaves.Width = narrow ? 108 : 161;
        MoodContent.Margin = new Thickness(narrow ? 14 : 21, compact ? 11 : 17, narrow ? 110 : 160, compact ? 12 : 18);
        MoodTitle.FontSize = compact ? 20 : 23;
        SongHeader.Margin = new Thickness(0, compact ? 9 : 18, 0, 4);
        SoundBar.Spacing = narrow ? 7 : 14;
        PlayBar.Spacing = narrow ? 3 : 8;
        BuildHeader();
        BuildTransport();
        Refresh();
    }

    private void BuildHeader()
    {
        BrowseBar.Children.Clear();
        FileBar.Children.Clear();
        var examples = Button(Row(8, Glyph(Symbol.LibraryBig), Text("Примеры"), Glyph(Symbol.ChevronDown, 14)),
            () => { }, "Открыть готовую последовательность");
        var presets = new MenuFlyout();
        presets.Items.Add(MenuItem("Новая последовательность", () => LoadExample(Session.Empty), Symbol.Plus));
        presets.Items.Add(new Separator());
        foreach (var p in Presets.All)
        {
            var preset = p;
            presets.Items.Add(MenuItem($"{preset.Title}    ·    {preset.Session.Key}", () => LoadExample(preset.Session)));
        }
        examples.Flyout = presets;
        BrowseBar.Children.Add(examples);
        BrowseBar.Children.Add(LabelButton(Symbol.ListMusic, "Каталог", async () => await Browse(false), "Каталог песен  ·  Ctrl+K"));
        FileBar.Children.Add(_narrow ? IconButton(Symbol.FolderOpen, async () => await OpenFile(), "Открыть  ·  Ctrl+O") :
            LabelButton(Symbol.FolderOpen, "Открыть", async () => await OpenFile(), "Открыть сеанс  ·  Ctrl+O"));
        FileBar.Children.Add(_narrow ? IconButton(Symbol.Save, async () => await SaveFile("json"), "Сохранить  ·  Ctrl+S") :
            LabelButton(Symbol.Save, "Сохранить", async () => await SaveFile("json"), "Сохранить сеанс  ·  Ctrl+S"));
        var export = Button(Row(8, Glyph(Symbol.ArrowDownToLine), Text("Экспорт", weight: FontWeight.Medium),
            Glyph(Symbol.ChevronDown, 14)), () => { }, "Экспортировать WAV или MIDI", "box");
        export.Flyout = new MenuFlyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Items =
            {
                MenuItem("Аудиозапись WAV…", async () => await SaveFile("wav"), Symbol.AudioWaveform),
                MenuItem("Ноты MIDI…", async () => await SaveFile("mid"), Symbol.Piano)
            }
        };
        FileBar.Children.Add(export);
        FileBar.Children.Add(Divider());
        FileBar.Children.Add(IconButton(Symbol.Settings, async () => await Settings(), "Настройки  ·  Ctrl+,", 20));
        FileBar.Children.Add(IconButton(Symbol.CircleQuestionMark, async () => await ShowHelp(), "Справка  ·  F1", 20));
    }

    private void DocumentChanged()
    {
        bool changedSound = Current.Steps != _shown.Steps || Current.Bpm != _shown.Bpm ||
            Current.Instrument != _shown.Instrument || Current.Rhythm != _shown.Rhythm;
        if (changedSound) Stop();
        _player.Loop = Current.Loop && !_preview;
        Refresh();
    }

    private void Refresh()
    {
        _shown = Current;
        Title = _fileName == null ? "Квинта · Кварто-квинтовый круг" : $"{Path.GetFileName(_fileName)} · Квинта";
        BuildWheel();
        BuildSequence();
        BuildAnalysis();
        SyncTransport();
        MarkPlaying();
    }

    private void LoadExample(Session example)
    {
        _fileName = null;
        if (Current == example) Refresh();
        else _editor.Apply(example);
        EditorScroll.Offset = default;
    }

    private void Add(Chord chord)
    {
        if (!HasRoom()) return;
        _editor.Add(chord);
        if (_preferences.Audition) Preview(chord);
    }

    private bool HasRoom()
    {
        if (Current.Steps.Length < Session.MaxSteps) return true;
        Notify($"В последовательности уже {Session.MaxSteps} аккорда. Удалите один или замените выбранный.");
        return false;
    }

    private void Transpose(int shift)
    {
        _editor.Apply(Current.Transpose(shift));
        Notify($"Новая тональность — {Current.Key.Name}");
    }
}
