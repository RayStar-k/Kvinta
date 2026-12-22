using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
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
    private Button _play = null!, _loop = null!, _stop = null!, _speaker = null!;
    private TextBlock _time = null!;
    private Slider _volume = null!;
    private int _lastVolume = 75;
    private Session? _previewTake;
    private Action? _previewFinished;
    private bool _preview => _previewTake != null;
    private Chord? PreviewChord => _previewTake != null && _player.Step >= 0
        ? _previewTake.Steps[_player.Step].Chord : null;

    private void BuildTransport()
    {
        PlayBar.Children.Clear();
        VolumeBar.Children.Clear();
        _play = Button("", PlayPause, "Играть  ·  Пробел", "primary");
        _play.Width = _play.Height = _short ? 48 : 54;
        _play.CornerRadius = new CornerRadius(30);
        _play.Padding = new Thickness(0);
        _stop = IconButton(Symbol.Square, Stop, "Остановить  ·  Esc", 19);
        _loop = IconButton(Symbol.Repeat2, () => _editor.Apply(Current with { Loop = !Current.Loop }),
            "Повторять последовательность  ·  L", 20);
        _time = Text("", _narrow ? 12 : 14, Brush("Body"), FontWeight.Medium);
        _time.MinWidth = _narrow ? 72 : 93;
        _time.Margin = new Thickness(_narrow ? 2 : 10, 0, 0, 0);
        PlayBar.Children.Add(_play);
        PlayBar.Children.Add(_stop);
        PlayBar.Children.Add(_loop);
        PlayBar.Children.Add(_time);

        _volume = new Slider
        {
            Minimum = 0,
            Maximum = 100,
            Value = _preferences.Volume,
            SmallChange = 2,
            LargeChange = 10,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            Width = _narrow ? 83 : 117,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(_volume, "Громкость проигрывателя");
        _speaker = IconButton(Symbol.Volume2, () =>
        {
            if (_volume.Value > 0) _lastVolume = (int)_volume.Value;
            _volume.Value = _volume.Value == 0 ? _lastVolume : 0;
        }, "Выключить или вернуть звук", 20);
        _volume.ValueChanged += (_, e) =>
        {
            _preferences = _preferences with { Volume = (int)Math.Round(e.NewValue) };
            TrySound(() => _player.SetVolume(_preferences.Volume));
            SetSpeaker();
        };
        VolumeBar.Children.Add(_speaker);
        VolumeBar.Children.Add(_volume);
        SetSpeaker();
    }

    private void SetSpeaker()
    {
        _speaker.Content = Glyph(_preferences.Volume == 0 ? Symbol.VolumeX :
            _preferences.Volume < 45 ? Symbol.Volume1 : Symbol.Volume2, 20);
        ToolTip.SetTip(_volume, $"Громкость {_preferences.Volume}%");
    }

    private void SyncTransport()
    {
        SoundBar.Children.Clear();
        var instrument = ChoiceButton(InstrumentName(Current.Instrument),
            Current.Instrument == Instrument.Guitar ? Symbol.Guitar : Symbol.Piano,
            "Инструмент", Current.Instrument, InstrumentName, value => ChangeTimbre(Current with { Instrument = value }));
        var pattern = ChoiceButton(Current.Rhythm.Name(), Symbol.AudioLines,
            "Ритм игры", Current.Rhythm, r => r.Name(), value => ChangeTimbre(Current with { Rhythm = value }));
        var rhythms = (MenuFlyout)pattern.Flyout!;
        rhythms.Items.Insert(0, new Separator());
        rhythms.Items.Insert(0, MenuItem("Сравнить ритмы…  ·  Ctrl+R", async () => await ChooseRhythm(), Symbol.AudioLines));
        SoundBar.Children.Add(instrument);
        SoundBar.Children.Add(pattern);
        var slower = IconButton(Symbol.Minus, () => ChangeTempo(-1), "Замедлить на 1 BPM", 15);
        var faster = IconButton(Symbol.Plus, () => ChangeTempo(1), "Ускорить на 1 BPM", 15);
        slower.IsEnabled = Current.Bpm > Session.MinBpm;
        faster.IsEnabled = Current.Bpm < Session.MaxBpm;
        var bpm = Button(Row(5, Text(Current.Bpm.ToString(), 16, Brush("Ink"), FontWeight.SemiBold),
            Text("BPM", 11.5, Brush("Muted"), FontWeight.SemiBold)), async () => await Tempo(),
            "Установить темп  ·  Ctrl+B");
        bpm.Padding = new Thickness(2, 0);
        bpm.MinWidth = 68;
        SoundBar.Children.Add(new Border
        {
            Background = Brush("Soft"),
            CornerRadius = new CornerRadius(9),
            Height = 42,
            Child = Row(0, slower, bpm, faster)
        });
        _loop.Classes.Set("active", Current.Loop);
        Hint(_loop, Current.Loop ? "Выключить повтор  ·  L" : "Повторять последовательность  ·  L");
        _play.IsEnabled = !Current.Steps.IsEmpty;
        UpdatePlayButton();
        UpdateTime();
    }

    private Button ChoiceButton<T>(string text, Symbol icon, string hint, T selected, Func<T, string> name,
        Action<T> change) where T : struct, Enum
    {
        var control = Button(Row(_narrow ? 6 : 9, Glyph(icon, 18, Brush("Body")),
            Text(text, _narrow ? 13 : 14, Brush("Ink"), FontWeight.Medium), Glyph(Symbol.ChevronDown, 15)),
            () => { }, $"{hint} · {text}", "box");
        control.MinWidth = _narrow ? 122 : 150;
        control.Height = 42;
        var menu = new MenuFlyout();
        foreach (var value in Enum.GetValues<T>())
            menu.Items.Add(MenuItem(name(value), () => change(value), value.Equals(selected) ? Symbol.Check : null));
        control.Flyout = menu;
        return control;
    }

    private void ChangeTempo(int delta) =>
        _editor.Apply(Current with { Bpm = Math.Clamp(Current.Bpm + delta, Session.MinBpm, Session.MaxBpm) });

    private void ChangeTimbre(Session next)
    {
        if (next == Current) return;
        bool restart = _player.State == PlaybackState.Playing && !_preview;
        _editor.Apply(next);
        if (restart) PlayPause();
        else if (_preferences.Audition && Current.Selected >= 0)
            Preview(Current.Steps[Current.Selected].Chord, useRhythm: true);
    }

    private void UpdatePlayButton()
    {
        bool playing = _player.State == PlaybackState.Playing && !_preview;
        var geometry = playing ? "M 3 2 H 10 V 22 H 3 Z M 15 2 H 22 V 22 H 15 Z" :
            "M 5 2 Q 5 0 7 1 L 23 11 Q 25 12 23 13 L 7 23 Q 5 24 5 22 Z";
        _play.Content = new PathIcon
        {
            Data = Geometry.Parse(geometry),
            Width = 21,
            Height = 21,
            Margin = new Thickness(playing ? 0 : 3, 0, 0, 0),
            Foreground = Brush("OnMint")
        };
        Hint(_play, playing ? "Пауза  ·  Пробел" : "Слушать  ·  Пробел");
        _stop.IsEnabled = _player.State != PlaybackState.Stopped;
    }

    private void PlayPause()
    {
        if (Current.Steps.IsEmpty) { Notify("Выберите аккорд на круге."); return; }
        TrySound(() =>
        {
            if (_preview || _player.State == PlaybackState.Stopped)
            {
                if (_preview) Stop();
                _player.Start(Current, _preferences.Volume);
            }
            else _player.TogglePause();
            _audioTimer.IsEnabled = _player.State == PlaybackState.Playing;
            UpdatePlayButton();
            MarkPlaying();
            UpdateTime();
        });
    }

    private void Preview(Chord chord, bool useRhythm = false)
    {
        var fragment = new Session(Current.Key, [new Step(chord, useRhythm ? Current.Rhythm.BeatsPerBar() : 2)], 0,
            useRhythm ? Current.Bpm : 128, Current.Instrument, useRhythm ? Current.Rhythm : Rhythm.Block);
        Audition(fragment);
    }

    private void Audition(Session fragment, Action? finished = null)
    {
        Stop();
        _previewTake = fragment;
        _previewFinished = finished;
        TrySound(() =>
        {
            _player.Start(fragment with { Loop = false }, _preferences.Volume);
            _audioTimer.Start();
            UpdatePlayButton();
            MarkPlaying();
            UpdateTime();
        });
    }

    private void Stop()
    {
        _audioTimer.Stop();
        _player.Stop();
        _previewTake = null;
        var callback = _previewFinished;
        _previewFinished = null;
        callback?.Invoke();
        if (_shown != Current) return;
        UpdatePlayButton();
        UpdateTime();
        MarkPlaying();
        ScrollToStep(Current.Selected);
    }

    private void UpdateSound()
    {
        TrySound(() =>
        {
            int old = _player.Step;
            _player.Pump();
            if (_player.State == PlaybackState.Stopped) Stop();
            else
            {
                if (old != _player.Step) MarkPlaying();
                UpdateTime();
            }
        });
    }

    private void UpdateTime()
    {
        var elapsed = _preview ? TimeSpan.Zero : _player.Elapsed;
        var duration = TimeSpan.FromSeconds(Math.Ceiling(Current.Duration.TotalSeconds));
        string time = Clock(elapsed) + " / " + Clock(duration);
        if (_time.Text != time) _time.Text = time;
        Progress.Width = _preview ? 0 : Transport.Bounds.Width * _player.Progress;
    }

    private void TrySound(Action action)
    {
        try { action(); }
        catch (Exception ex) when (IsInputError(ex))
        {
            Stop();
            Notify(ex.Message + " Можно экспортировать WAV или MIDI.", error: true);
        }
    }
}
