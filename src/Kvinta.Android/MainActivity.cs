using Android.Content.PM;
using Android.App;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using Kvinta.Core.Catalog;
using Kvinta.Core.Composition;
using Kvinta.Core.Storage;
using Kvinta.Core.Theory;
using static Kvinta.Mobile.Palette;
using Orientation = Android.Widget.Orientation;

namespace Kvinta.Mobile;

[Activity(Label = "Квинта", MainLauncher = true, Exported = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
public sealed partial class MainActivity : Activity
{
    private Editor _editor = null!;
    private readonly StudioPlayer _player = new();
    private Session Current => _editor.Current;
    private Chord Selected => Current.Selected < 0 ? Current.Key.Tonic : Current.Steps[Current.Selected].Chord;
    private string DraftPath => System.IO.Path.Combine(FilesDir!.AbsolutePath, "draft.json");
    private FifthsWheel _wheel = null!;
    private LinearLayout _degrees = null!, _steps = null!, _analysis = null!;
    private HorizontalScrollView _strip = null!;
    private ScrollView _scroll = null!;
    private TextView _key = null!, _undo = null!, _redo = null!, _phrase = null!, _play = null!,
        _instrument = null!, _rhythm = null!, _tempo = null!, _loop = null!;
    private int _playingStep = -1, _generation;
    private bool _solfege, _audition = true;
    private static readonly string[] Instruments = ["Пианино", "Гитара", "Электропиано", "Синтезатор"];

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        VolumeControlStream = Android.Media.Stream.Music;
        Session initial = Presets.Find("pop").Session;
        try
        {
            if (File.Exists(DraftPath)) initial = SessionStore.Load(DraftPath);
        }
        catch (Exception ex) { Notify($"Не удалось открыть черновик. {ex.Message}"); }
        var settings = GetPreferences(Android.Content.FileCreationMode.Private)!;
        _solfege = settings.GetBoolean("solfege", false);
        _audition = settings.GetBoolean("audition", true);
        _editor = new Editor(initial);
        Compose();
        _editor.Changed += (_, _) =>
        {
            StopMusic(redraw: false);
            Refresh();
        };
        Refresh();
    }

    protected override void OnPause()
    {
        StopMusic();
        try { SessionStore.Save(DraftPath, Current); }
        catch (Exception ex) { Notify($"Не удалось сохранить черновик. {ex.Message}"); }
        base.OnPause();
    }

    private int Dp(int value) => (int)Math.Round(value * Resources!.DisplayMetrics!.Density);

    private LinearLayout Panel(bool horizontal = false)
    {
        var panel = new LinearLayout(this) { Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical };
        if (horizontal) panel.SetGravity(GravityFlags.CenterVertical);
        return panel;
    }

    private TextView Label(string text, int size, Color ink, bool bold = false)
    {
        var label = new TextView(this) { Text = text, TextSize = size, Gravity = GravityFlags.CenterVertical };
        label.SetTextColor(ink);
        if (bold) label.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        return label;
    }

    private void PaintButton(TextView button, Color background, Color ink)
    {
        button.SetTextColor(ink);
        var fill = new GradientDrawable();
        fill.SetCornerRadius(Dp(11));
        fill.SetColor(background);
        button.Background = new RippleDrawable(ColorStateList.ValueOf(Color.Argb(65, 255, 255, 255)), fill, null);
    }

    private TextView Button(string title, Action run, int size = 14, string? name = null)
    {
        var button = Label(title, size, Ink, true);
        button.Gravity = GravityFlags.Center;
        button.Focusable = true;
        button.ContentDescription = name;
        button.SetPadding(Dp(3), 0, Dp(3), 0);
        button.SetMaxLines(2);
        PaintButton(button, Soft, Ink);
        button.Click += (_, _) => Guard(run);
        return button;
    }

    private void Guard(Action run)
    {
        try { run(); }
        catch (Exception ex) { Notify(ex.Message); }
    }

    private void Notify(string message) => Toast.MakeText(this, message, ToastLength.Short)?.Show();

    private void Add(LinearLayout parent, View view, int height = -2, int width = -1,
        float weight = 0, int gap = 0, int top = 0)
    {
        var layout = new LinearLayout.LayoutParams(width < 0 ? width : Dp(width),
            height < 0 ? height : Dp(height), weight) { LeftMargin = Dp(gap), TopMargin = Dp(top) };
        parent.AddView(view, layout);
    }

    private void Compose()
    {
        var root = Panel();
        root.SetFitsSystemWindows(true);
        root.SetBackgroundColor(CanvasColor);
        var body = Panel();
        body.SetPadding(Dp(14), Dp(9), Dp(14), Dp(22));
        _scroll = new ScrollView(this) { VerticalScrollBarEnabled = false };
        _scroll.AddView(body);
        Add(root, _scroll, 0, weight: 1);

        var header = Panel(true);
        var mark = new ImageView(this);
        mark.SetImageResource(Resource.Drawable.kvinta);
        Add(header, mark, 32, 32);
        Add(header, Label("Квинта", 23, Ink, true), 44, 0, 1, 9);
        Add(header, Button("Примеры", Examples), 42, 94);
        Add(header, Button("•••", Menu, 18, "Меню"), 42, 46, gap: 7);
        Add(body, header);

        var keyRow = Panel(true);
        Add(keyRow, Button("−", () => _editor.Apply(Current.Transpose(-1)), 23, "На полутон ниже"), 42, 46);
        Add(keyRow, _key = Button("", ChooseKey, 16), 42, 0, 1, 7);
        PaintButton(_key, CanvasColor, Mint);
        Add(keyRow, Button("+", () => _editor.Apply(Current.Transpose(1)), 23, "На полутон выше"), 42, 46, gap: 7);
        Add(body, keyRow, top: 9);
        Add(body, _wheel = new FifthsWheel(this, Append, Audition, ChordMenu), top: 5);
        Add(body, _degrees = Panel(true), top: 6);

        var phrase = Panel(true);
        Add(phrase, _phrase = Label("", 16, Ink, true), 44, 0, 1);
        Add(phrase, _undo = Button("↶", _editor.Undo, 23, "Отменить"), 42, 44);
        Add(phrase, _redo = Button("↷", _editor.Redo, 23, "Повторить"), 42, 44, gap: 6);
        Add(phrase, Button("Ввод", EditPhrase), 42, 61, gap: 6);
        Add(body, phrase, top: 12);
        _strip = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = false };
        _strip.AddView(_steps = Panel(true));
        Add(body, _strip, 62, top: 8);
        Add(body, _analysis = Panel(), top: 12);

        var transport = Panel();
        transport.SetBackgroundColor(PanelColor);
        transport.SetPadding(Dp(14), Dp(9), Dp(14), Dp(12));
        var sound = Panel(true);
        Add(sound, _instrument = Button("", ChangeInstrument, 13), 42, 0, 1.24f);
        Add(sound, _rhythm = Button("", ChangeRhythm, 13), 42, 0, 1.12f, 6);
        Add(sound, _tempo = Button("", ChangeTempo, 13), 42, 0, 1, 6);
        Add(transport, sound);
        var player = Panel(true);
        Add(player, _play = Button("", Play, 16), 48, 0, 1);
        PaintButton(_play, Mint, Dark);
        Add(player, Button("■", StopMusic, 20, "Стоп"), 48, 52, gap: 7);
        Add(player, _loop = Button("Повтор", () => _editor.Apply(Current with { Loop = !Current.Loop })), 48, 84, gap: 7);
        Add(transport, player, top: 7);
        Add(root, transport);
        SetContentView(root);
    }

    private void Refresh()
    {
        var s = Current;
        _key.Text = $"{s.Key}   ·   {s.Key.Name}   ▾";
        _instrument.Text = Instruments[(int)s.Instrument];
        _rhythm.Text = s.Rhythm.Name();
        _tempo.Text = $"{s.Bpm} BPM";
        _phrase.Text = $"Фраза  ·  {s.Steps.Length}/{Session.MaxSteps}";
        _undo.Enabled = _editor.CanUndo;
        _redo.Enabled = _editor.CanRedo;
        _undo.Alpha = _undo.Enabled ? 1 : .35f;
        _redo.Alpha = _redo.Enabled ? 1 : .35f;
        PaintButton(_loop, s.Loop ? Dark : Soft, s.Loop ? Mint : Body);
        _loop.ContentDescription = s.Loop ? "Выключить повтор" : "Включить повтор";
        _degrees.RemoveAllViews();
        for (int i = 1; i <= 7; i++)
        {
            int degree = i;
            var chord = s.Key.At(i);
            var button = Button($"{s.Key.Symbol(chord)}\n{s.Key.Degree(chord)}", () => Append(chord), 12);
            button.LongClick += (_, e) =>
            {
                e.Handled = true;
                DegreeMenu(degree);
            };
            PaintButton(button, Blend(PanelColor, Hue(chord), .12f), Hue(chord));
            Add(_degrees, button, 49, 0, 1, i == 1 ? 0 : 4);
        }

        _steps.RemoveAllViews();
        for (int i = 0; i < s.Steps.Length; i++)
        {
            int index = i;
            var step = s.Steps[i];
            var button = Button($"{s.Key.Symbol(step.Chord)}\n{s.Key.Degree(step.Chord)}  ·  {step.Beats}",
                () => SelectStep(index), 15);
            button.LongClick += (_, e) =>
            {
                e.Handled = true;
                StepMenu(index);
            };
            Add(_steps, button, 62, 80, gap: i == 0 ? 0 : 7);
        }
        if (s.Steps.IsEmpty) Add(_steps, Label("Нажмите на сектор круга, чтобы начать", 14, Muted), 62, -2);
        Highlight(-1);
        Analyze(s);
    }

    private void Analyze(Session s)
    {
        _analysis.RemoveAllViews();
        if (!s.Steps.IsEmpty)
        {
            var tools = Panel(true);
            Add(tools, Button("Изменить шаг", () => StepMenu(Current.Selected)), 44, 0, 1);
            Add(tools, Button("Удалить", () => _editor.Remove(Current.Selected)), 44, 87, gap: 6);
            Add(tools, Button("Очистить", _editor.Clear), 44, 85, gap: 6);
            Add(_analysis, tools);
        }
        var mood = Harmony.Describe(s);
        Add(_analysis, Label(mood.Title, 20, Indigo, true), top: 18);
        Add(_analysis, Label(mood.Explanation, 15, Body), top: 6);
        if (mood.Performance.Length > 0) Add(_analysis, Label(mood.Performance, 14, Muted), top: 5);
        if (s.Steps.Length < Session.MaxSteps)
        {
            Add(_analysis, Label("Дальше", 18, Ink, true), top: 17);
            foreach (var hint in Harmony.Suggest(s))
            {
                var next = Button($"{s.Key.Symbol(hint.Chord)}    ·    {hint.Intent}    +", () => Append(hint.Chord), 15);
                PaintButton(next, Blend(PanelColor, Hue(hint.Chord), .10f), Hue(hint.Chord));
                Add(_analysis, next, 46, top: 10);
                Add(_analysis, Label(hint.Reason, 14, Body), top: 5);
            }
        }
        var matches = SongCatalog.Find(s);
        Add(_analysis, Label($"В песнях  ·  {matches.Count}", 18, Ink, true), top: 18);
        foreach (var match in matches.Take(3))
        {
            var song = match.Song;
            Add(_analysis, Button($"{song.Artist} — {song.Title}\n{match.Description}",
                () => SongInfo(song)), 64, top: 8);
        }
        Add(_analysis, Button("Каталог песен", Catalog), 46, top: 10);
        Add(_analysis, Label("Удерживайте сектор для выбора аккорда или тоники. " +
            "Удерживайте ступень для прогноза настроения. Нажмите в центр круга, чтобы услышать аккорд.", 14, Muted), top: 16);
    }

    private void Highlight(int playing)
    {
        _playingStep = playing;
        var s = Current;
        int active = playing >= 0 ? playing : s.Selected;
        _wheel.Show(s.Key, active >= 0 ? s.Steps[active].Chord : s.Key.Tonic, _solfege);
        for (int i = 0; i < s.Steps.Length; i++)
        {
            var tint = Hue(s.Steps[i].Chord);
            var button = (TextView)_steps.GetChildAt(i)!;
            PaintButton(button, active == i ? tint : Blend(PanelColor, tint, .12f), active == i ? CanvasColor : tint);
            if (i != active) continue;
            _strip.Post(() =>
            {
                if (button.Left < _strip.ScrollX) _strip.SmoothScrollTo(button.Left, 0);
                if (button.Right > _strip.ScrollX + _strip.Width) _strip.SmoothScrollTo(button.Right - _strip.Width, 0);
            });
        }
        _play.Text = _player.Playing && !_player.Paused ? "Ⅱ   Пауза" : _player.Paused ? "▶   Дальше" : "▶   Играть";
    }

    private void SelectStep(int index)
    {
        StopMusic();
        _editor.Select(index);
        if (_audition) Audition(Selected);
    }

    private void Append(Chord chord)
    {
        if (Current.Steps.Length == Session.MaxSteps) { Notify("В ряду уже 32 аккорда."); return; }
        _editor.Add(chord);
        if (_audition) Audition(chord);
    }

    private void Audition(Chord chord) =>
        StartMusic(Current with { Steps = [new Step(chord, 2)], Selected = 0, Loop = false }, true);

    private void StopMusic() => StopMusic(redraw: true);

    private void StopMusic(bool redraw)
    {
        _generation++;
        _player.Stop();
        if (redraw && _playingStep >= 0) Highlight(-1);
    }

    private void Play()
    {
        if (_player.Playing)
        {
            _player.TogglePause();
            Highlight(_playingStep);
            return;
        }
        if (Current.Steps.IsEmpty) { Notify("Добавьте аккорд на круге."); return; }
        StartMusic(Current, false);
    }

    private async void StartMusic(Session session, bool preview)
    {
        StopMusic();
        int generation = _generation;
        try
        {
            await _player.StartAsync(session, preview, step =>
            {
                if (!preview) RunOnUiThread(() =>
                {
                    if (generation == _generation && step != _playingStep) Highlight(step);
                });
            });
        }
        catch (Exception ex) { if (generation == _generation) Notify($"Ошибка звука. {ex.Message}"); }
        finally { if (generation == _generation && !preview) Highlight(-1); }
    }
}
