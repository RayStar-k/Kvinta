using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kvinta.Core.Composition;
using Kvinta.Core.Storage;
using Kvinta.Core.Theory;
using Kvinta.Desktop;
using Kvinta.Desktop.Controls;
using Kvinta.Desktop.Views;
using Kvinta.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace Kvinta.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().WithInterFont().UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public class WindowTests
{
    private sealed class Studio : IDisposable
    {
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("KvintaUI");
        public string Folder => _folder.FullName;
        public MemoryOutput Output { get; } = new();
        public MainWindow Window { get; }

        public Studio(params string[] args)
        {
            Window = new MainWindow(args, Folder, Output);
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            if (Window.IsVisible) Window.Close();
            _folder.Delete(true);
        }
    }

    private static void Key(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        if (window.IsVisible) window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(Window window, Control control)
    {
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Button ButtonWith(Window window, string name) =>
        window.GetVisualDescendants().OfType<Button>().First(b =>
            AutomationProperties.GetName(b)?.Contains(name, StringComparison.OrdinalIgnoreCase) == true);

    private static async Task WaitFor(Func<bool> ready)
    {
        for (int i = 0; i < 100; i++)
        {
            Dispatcher.UIThread.RunJobs();
            if (ready()) return;
            await Task.Delay(15);
        }
        Assert.Fail("Окно не перешло в ожидаемое состояние.");
    }

    [Fact]
    public void KeySignaturesOnTheWheelMatchBothRingsAndUseTheRightEnharmonic()
    {
        foreach (var key in MusicalKey.Circle.SelectMany(k => new[] { k, k.Relative }))
            for (int i = 0; i < 12; i++)
            {
                var pair = FifthsWheel.Sector(key, i);
                var major = Chord.Parse(pair.Major);
                var minor = Chord.Parse(pair.Minor);
                Assert.Equal(MusicalKey.Circle[i].Tonic, major);
                Assert.Equal(MusicalKey.Circle[i].Relative.Tonic, minor);
                Assert.Equal(major, new MusicalKey(pair.Signature * 7).Tonic);
                if (!key.Contains(major)) continue;
                Assert.Equal(key.Symbol(major), pair.Major);
                Assert.Equal(key.Symbol(minor), pair.Minor);
                Assert.InRange(pair.Signature - key.Signature, -1, 1);
            }
    }

    [AvaloniaFact]
    public async Task EveryWheelSectorHasCorrectPitchAndClickAddsTheIntendedChord()
    {
        using var studio = new Studio("--empty");
        var window = studio.Window;
        var wheel = window.FindControl<FifthsWheel>("Wheel")!;
        await WaitFor(() => wheel.Bounds.Height > 250);
        double radius = Math.Min(wheel.Bounds.Width, wheel.Bounds.Height) * .495;
        Point Sector(int index, bool minor)
        {
            double angle = index * Math.Tau / 12;
            double distance = radius * (minor ? .46 : .74);
            return new(wheel.Bounds.Width * .5 + Math.Sin(angle) * distance,
                wheel.Bounds.Height * .5 - Math.Cos(angle) * distance);
        }
        for (int i = 0; i < 12; i++)
        {
            Assert.Equal(MusicalKey.Circle[i].Tonic, wheel.Hit(Sector(i, false)));
            Assert.Equal(MusicalKey.Circle[i].Relative.Tonic, wheel.Hit(Sector(i, true)));
        }
        Assert.Null(wheel.Hit(new Point(0, 0)));
        foreach (var sector in new[] { Sector(0, false), Sector(1, false), Sector(0, true), Sector(11, false) })
        {
            var point = wheel.TranslatePoint(sector, window)!.Value;
            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
        }
        await WaitFor(() => window.Document.Current.Steps.Length == 4);
        Assert.Equal("C G Am F", window.Document.Current.Sequence);
        Assert.Equal("Светлая грусть", window.FindControl<TextBlock>("MoodTitle")!.Text);
        Assert.True(studio.Output.QueuedBytes > 0);
        Assert.NotNull(ButtonWith(window, "Let It Be"));
        Key(window, PhysicalKey.Escape);
        Assert.Equal(0, studio.Output.QueuedBytes);
    }

    [AvaloniaFact]
    public async Task DegreeButtonsShowTheResultBeforeClickAndRefreshAfterUndo()
    {
        using var studio = new Studio("--key", "C", "--chords", "C G Am");
        var window = studio.Window;
        var scale = window.FindControl<Grid>("ScaleButtons")!;
        var title = window.FindControl<TextBlock>("MoodTitle")!;
        var wheel = window.FindControl<FifthsWheel>("Wheel")!;
        var hint = window.FindControl<TextBlock>("WheelHint")!;
        Button Degree(int i) => (Button)scale.Children[i - 1];
        string? Forecast(int i) => Degree(i).GetVisualDescendants().OfType<TextBlock>().Last().Text?.Replace('\n', ' ');
        await WaitFor(() => Degree(4).Bounds.Width > 0);
        var before = window.Document.Current;
        Assert.Equal(7, scale.Children.Count);
        for (int i = 1; i <= 7; i++)
        {
            var mood = Harmony.Preview(before, before.Key.At(i))!;
            Assert.Equal(mood.Title, Forecast(i));
            Assert.Contains(mood.Explanation, AutomationProperties.GetName(Degree(i)));
        }

        var radius = Math.Min(wheel.Bounds.Width, wheel.Bounds.Height) * .495;
        var f = new Point(wheel.Bounds.Width / 2 - .37 * radius, wheel.Bounds.Height / 2 - .64 * radius);
        window.MouseMove(wheel.TranslatePoint(f, window)!.Value);
        Assert.Contains("Светлая грусть", hint.Text);
        Assert.Contains("active", Degree(4).Classes);
        Assert.Equal("Драма", title.Text);
        Assert.Same(before, window.Document.Current);
        Assert.False(window.Document.CanUndo);
        Assert.Equal(0, studio.Output.QueuedBytes);
        window.MouseMove(new Point(1, 1));
        Assert.DoesNotContain("active", Degree(4).Classes);

        var predicted = Forecast(4);
        Click(window, Degree(4));
        Assert.Equal("C G Am F", window.Document.Current.Sequence);
        Assert.Equal(predicted, title.Text);
        await WaitFor(() => Degree(4).Bounds.Width > 0);
        Assert.Equal("Уют", Forecast(1));
        Key(window, PhysicalKey.Z, RawInputModifiers.Control);
        await WaitFor(() => Degree(4).Bounds.Width > 0);
        Assert.Equal(predicted, Forecast(4));
        Assert.True(window.Document.CanRedo);
    }

    [AvaloniaFact]
    public async Task WheelKeyboardForecastFollowsFocusAndEnterAddsItsChord()
    {
        using var studio = new Studio("--key", "C", "--chords", "C G Am");
        var window = studio.Window;
        var wheel = window.FindControl<FifthsWheel>("Wheel")!;
        var hint = window.FindControl<TextBlock>("WheelHint")!;
        await WaitFor(() => wheel.Bounds.Height > 250);
        Assert.True(wheel.Focus(NavigationMethod.Tab));
        Key(window, PhysicalKey.ArrowLeft);
        Assert.Contains("Светлая грусть", hint.Text);
        Assert.Contains("Светлая грусть", AutomationProperties.GetHelpText(wheel));
        Assert.Equal("C G Am", window.Document.Current.Sequence);
        Key(window, PhysicalKey.Enter);
        Assert.Equal("C G Am F", window.Document.Current.Sequence);
        Assert.Equal("Светлая грусть", window.FindControl<TextBlock>("MoodTitle")!.Text);
    }

    [AvaloniaFact]
    public void KeysEditTransposeAndUndoAndPlayWithoutAudioHardware()
    {
        using var studio = new Studio("--empty");
        var window = studio.Window;
        Key(window, PhysicalKey.Digit2, RawInputModifiers.Shift);
        Key(window, PhysicalKey.Digit5, RawInputModifiers.Shift);
        Key(window, PhysicalKey.Digit1, RawInputModifiers.Shift);
        Assert.Equal("Dm7 G7 Cmaj7", window.Document.Current.Sequence);
        Key(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        Assert.Equal("Dm7 Cmaj7 G7", window.Document.Current.Sequence);
        Key(window, PhysicalKey.Z, RawInputModifiers.Control);
        Key(window, PhysicalKey.Equal);
        Key(window, PhysicalKey.Equal);
        Assert.Equal("Em7 A7 Dmaj7", window.Document.Current.Sequence);
        Key(window, PhysicalKey.Space);
        Assert.False(studio.Output.Paused);
        Key(window, PhysicalKey.Space);
        Assert.True(studio.Output.Paused);
        Key(window, PhysicalKey.Escape);
        Assert.Equal(0, studio.Output.QueuedBytes);
        Key(window, PhysicalKey.D, RawInputModifiers.Control);
        Assert.Equal(4, window.Document.Current.Steps.Length);
        Key(window, PhysicalKey.Delete);
        Assert.Equal(3, window.Document.Current.Steps.Length);
        Key(window, PhysicalKey.N, RawInputModifiers.Control);
        Assert.Empty(window.Document.Current.Steps);
    }

    [AvaloniaFact]
    public async Task TextEntryRejectsMistakesKeepsInputAndCommitsValidSession()
    {
        using var studio = new Studio("--preset", "pop");
        var window = studio.Window;
        Key(window, PhysicalKey.E, RawInputModifiers.Control);
        await WaitFor(() => window.OwnedWindows.Count == 1);
        var dialog = Assert.Single(window.OwnedWindows);
        var input = Assert.Single(dialog.GetVisualDescendants().OfType<TextBox>());
        input.Text = "Em7 ? F#";
        Key(dialog, PhysicalKey.Enter);
        Assert.Single(window.OwnedWindows);
        Assert.Equal("Em7 ? F#", input.Text);
        Assert.Equal("C G Am F", window.Document.Current.Sequence);
        input.Text = "Dm7:2 G7:2 Cmaj7";
        Key(dialog, PhysicalKey.Enter);
        await WaitFor(() => window.OwnedWindows.Count == 0);
        Assert.Equal("Dm7:2 G7:2 Cmaj7", window.Document.Current.Sequence);
        Assert.Equal(8, window.Document.Current.TotalBeats);
        Key(window, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal("C G Am F", window.Document.Current.Sequence);
    }

    [AvaloniaFact]
    public async Task ComparePreviewsWithoutEditingAndCommitsOnlyTheChosenPerformance()
    {
        using var studio = new Studio("--chords", "Dm7:2 G7:2 Cmaj7", "--loop");
        var window = studio.Window;
        var original = window.Document.Current;

        async Task<Window> PreviewAlternative()
        {
            Key(window, PhysicalKey.M, RawInputModifiers.Control);
            await WaitFor(() => window.OwnedWindows.Count == 1);
            var dialog = Assert.Single(window.OwnedWindows);
            var choice = ButtonWith(dialog, "Энергичный ритм");
            await WaitFor(() => choice.Bounds.Width > 0);
            Click(dialog, choice);
            Assert.True(studio.Output.QueuedBytes > 0);
            Assert.Same(original, window.Document.Current);
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(),
                t => t.Text?.Contains("Быстрый темп") == true);
            return dialog;
        }

        var first = await PreviewAlternative();
        Click(first, ButtonWith(first, "Энергичный ритм"));
        Assert.Equal(0, studio.Output.QueuedBytes);
        Key(first, PhysicalKey.Escape);
        await WaitFor(() => window.OwnedWindows.Count == 0);
        Assert.Same(original, window.Document.Current);
        Assert.False(window.Document.CanUndo);

        var second = await PreviewAlternative();
        Click(second, ButtonWith(second, "Применить выбранное"));
        await WaitFor(() => window.OwnedWindows.Count == 0 && window.Document.CanUndo);
        Assert.Equal(0, studio.Output.QueuedBytes);
        Assert.Equal(original with { Bpm = 132, Rhythm = Rhythm.Pulse, Instrument = Instrument.Electric },
            window.Document.Current);
        Key(window, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Same(original, window.Document.Current);
    }

    [AvaloniaFact]
    public async Task RhythmAuditionsAreTemporaryAndApplyOnlyTheChosenPattern()
    {
        using var studio = new Studio("--chords", "Cmaj7:2 Am7:3 F G7", "--instrument", "guitar", "--loop");
        var window = studio.Window;
        var original = window.Document.Current;
        async Task<Window> Open()
        {
            Key(window, PhysicalKey.R, RawInputModifiers.Control);
            await WaitFor(() => window.OwnedWindows.Count == 1);
            var dialog = Assert.Single(window.OwnedWindows);
            await WaitFor(() => ButtonWith(dialog, "Прослушать · Шестёрка").Bounds.Width > 0);
            return dialog;
        }

        var first = await Open();
        foreach (var rhythm in Enum.GetValues<Rhythm>())
        {
            Click(first, ButtonWith(first, $"Прослушать · {rhythm.Name()}"));
            Assert.True(studio.Output.QueuedBytes > 0);
            Assert.Same(original, window.Document.Current);
            Assert.Contains(first.GetVisualDescendants().OfType<TextBlock>(), b => b.Text == rhythm.Description());
        }
        Key(first, PhysicalKey.Escape);
        await WaitFor(() => window.OwnedWindows.Count == 0);
        Assert.False(window.Document.CanUndo);
        Assert.Equal(0, studio.Output.QueuedBytes);

        var second = await Open();
        var choice = ButtonWith(second, "Прослушать · Шаффл");
        Click(second, choice);
        Click(second, choice);
        Assert.Equal(0, studio.Output.QueuedBytes);
        Click(second, ButtonWith(second, "Применить выбранный ритм"));
        await WaitFor(() => window.OwnedWindows.Count == 0);
        Assert.Equal(original with { Rhythm = Rhythm.Shuffle }, window.Document.Current);
        Assert.NotNull(ButtonWith(window, "Ритм игры · Шаффл"));
        Key(window, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Same(original, window.Document.Current);
    }

    [AvaloniaFact]
    public async Task WaltzRewritesDurationsOnlyWhenRequestedAndIsUndoableInOneStep()
    {
        using var studio = new Studio("--chords", "Am:2 Dm E7:6 Am");
        var window = studio.Window;
        var original = window.Document.Current;
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        foreach (bool changeDurations in new[] { false, true })
        {
            Key(window, PhysicalKey.R, RawInputModifiers.Control);
            await WaitFor(() => window.OwnedWindows.Count == 1);
            var dialog = Assert.Single(window.OwnedWindows);
            var waltz = ButtonWith(dialog, "Прослушать · Вальс");
            await WaitFor(() => waltz.Bounds.Height > 0);
            Click(dialog, waltz);
            var option = Assert.Single(dialog.GetVisualDescendants().OfType<CheckBox>());
            await WaitFor(() => option.IsVisible && option.Bounds.Height > 0);
            Assert.False(option.IsChecked);
            if (changeDurations) Click(dialog, option);
            Assert.Same(original, window.Document.Current);
            Click(dialog, ButtonWith(dialog, "Применить выбранный ритм"));
            await WaitFor(() => window.OwnedWindows.Count == 0);
            Assert.Equal(Rhythm.Waltz, window.Document.Current.Rhythm);
            Assert.Equal(changeDurations ? "Am:3 Dm:3 E7:3 Am:3" : original.Sequence, window.Document.Current.Sequence);
            Assert.Equal(original.Selected, window.Document.Current.Selected);
            Key(window, PhysicalKey.Z, RawInputModifiers.Control);
            Assert.Same(original, window.Document.Current);
        }
    }

    [AvaloniaFact]
    public async Task EmptyRhythmAuditionUsesTheTonicWithoutCreatingSteps()
    {
        using var studio = new Studio("--empty", "--key", "Dm");
        var window = studio.Window;
        Key(window, PhysicalKey.R, RawInputModifiers.Control);
        await WaitFor(() => window.OwnedWindows.Count == 1);
        var dialog = Assert.Single(window.OwnedWindows);
        var strum = ButtonWith(dialog, "Прослушать · Восьмёрка");
        await WaitFor(() => strum.Bounds.Width > 0);
        Click(dialog, strum);
        Assert.True(studio.Output.QueuedBytes > 0);
        Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), b => b.Text?.Contains('↑') == true);
        Click(dialog, ButtonWith(dialog, "Применить выбранный ритм"));
        await WaitFor(() => window.OwnedWindows.Count == 0);
        Assert.Empty(window.Document.Current.Steps);
        Assert.Equal(Rhythm.Strum8, window.Document.Current.Rhythm);
        Key(window, PhysicalKey.Digit1);
        Assert.Equal("Dm", window.Document.Current.Sequence);
    }

    [AvaloniaFact]
    public async Task NewestStepStaysVisibleInALongProgression()
    {
        string chords = string.Join(" ", Enumerable.Repeat("C", Session.MaxSteps - 1));
        using var studio = new Studio("--chords", chords);
        var window = studio.Window;
        var strip = window.FindControl<ScrollViewer>("StripScroll")!;
        await WaitFor(() => strip.Viewport.Width > 0);
        Key(window, PhysicalKey.Digit5);
        var last = ButtonWith(window, $"Шаг {Session.MaxSteps} · G");
        await WaitFor(() => last.Bounds.Width > 0 && strip.Offset.X > 0);
        var left = last.TranslatePoint(default, strip)!.Value.X;
        Assert.InRange(left, -1, strip.Viewport.Width - last.Bounds.Width + 1);
        Key(window, PhysicalKey.Digit4);
        Assert.Equal(Session.MaxSteps, window.Document.Current.Steps.Length);
        Assert.Equal(Chord.Parse("G"), window.Document.Current.Steps[^1].Chord);
    }

    [AvaloniaFact]
    public async Task CatalogFiltersAndImportsARealSongWithoutNetwork()
    {
        using var studio = new Studio("--empty");
        var window = studio.Window;
        Key(window, PhysicalKey.K, RawInputModifiers.Control);
        await WaitFor(() => window.OwnedWindows.Count == 1);
        var catalog = Assert.Single(window.OwnedWindows);
        var search = Assert.Single(catalog.GetVisualDescendants().OfType<TextBox>());
        search.Text = "сплин";
        await WaitFor(() => catalog.GetVisualDescendants().OfType<DiscArt>().Count() == 2);
        var row = ButtonWith(catalog, "Выхода нет · Припев");
        await WaitFor(() => row.Bounds.Width > 0);
        Click(catalog, row);
        await WaitFor(() => catalog.OwnedWindows.Count == 1);
        var detail = Assert.Single(catalog.OwnedWindows);
        var load = ButtonWith(detail, "Открыть фрагмент");
        await WaitFor(() => load.Bounds.Width > 0);
        Click(detail, load);
        await WaitFor(() => window.OwnedWindows.Count == 0);
        Assert.Equal("Em C G D", window.Document.Current.Sequence);
        Assert.Equal("Em", window.Document.Current.Key.ToString());
    }

    [AvaloniaFact]
    public async Task F1IncludesKeyboardAndCommandLineHelpAndCanBeDismissed()
    {
        using var studio = new Studio();
        var window = studio.Window;
        Key(window, PhysicalKey.F1);
        await WaitFor(() => window.OwnedWindows.Count == 1);
        var dialog = Assert.Single(window.OwnedWindows);
        var help = dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
        Assert.Contains(help, text => text?.Contains("Ctrl+S") == true);
        Assert.Contains(help, text => text?.Contains("--chords") == true);
        Key(dialog, PhysicalKey.Escape);
        await WaitFor(() => window.OwnedWindows.Count == 0);
    }

    [AvaloniaFact]
    public void InvalidOpenPreservesDraftAndValidLoadSurvivesRestart()
    {
        using var studio = new Studio();
        var window = studio.Window;
        var file = Path.Combine(studio.Folder, "новый сеанс.json");
        var initial = window.Document.Current;
        File.WriteAllText(file, "{}");
        window.LoadFile(file);
        Assert.Same(initial, window.Document.Current);
        Assert.True(window.FindControl<Border>("Notice")!.IsVisible);
        var saved = Presets.Find("minor").Session with { Bpm = 145, Selected = 2, Loop = true };
        SessionStore.Save(file, saved);
        window.LoadFile(file);
        window.Close();
        var reopened = new MainWindow([], studio.Folder, new MemoryOutput());
        try
        {
            reopened.Show();
            Assert.Equal(SessionStore.Serialize(saved), SessionStore.Serialize(reopened.Document.Current));
        }
        finally { reopened.Close(); }
    }

    [AvaloniaFact]
    public async Task CompactLightLayoutKeepsPlayerAndWheelWithinWindow()
    {
        using var studio = new Studio("--preset", "cinema");
        var window = studio.Window;
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Key(window, PhysicalKey.Comma, RawInputModifiers.Control);
        await WaitFor(() => window.OwnedWindows.Count == 1);
        var settings = Assert.Single(window.OwnedWindows);
        var theme = settings.GetVisualDescendants().OfType<CheckBox>().First();
        theme.IsChecked = false;
        var save = ButtonWith(settings, "Применить настройки");
        await WaitFor(() => save.Bounds.Width > 0);
        Click(settings, save);
        await WaitFor(() => window.ActualThemeVariant == ThemeVariant.Light);
        foreach (var name in new[] { "Wheel", "PlayBar", "SoundBar", "VolumeBar", "KeyBar", "ScaleButtons" })
        {
            var control = window.FindControl<Control>(name)!;
            var at = control.TranslatePoint(default, window)!.Value;
            Assert.True(control.Bounds.Width > 0);
            Assert.InRange(at.X, 0, window.ClientSize.Width - control.Bounds.Width + 1);
            Assert.InRange(at.Y, 0, window.ClientSize.Height - control.Bounds.Height + 1);
        }
    }
}
