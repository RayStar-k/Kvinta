using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Kvinta.Core.Composition;
using Kvinta.Core.Storage;
using Kvinta.Sound;

namespace Kvinta.Desktop.Views;

public partial class MainWindow
{
    private bool _exporting;
    private static readonly FilePickerFileType ProjectType = new("Сеанс «Квинты»") { Patterns = ["*.json"] };

    private async void HandleKeys(object? sender, KeyEventArgs e)
    {
        if (OwnedWindows.Count != 0) return;
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        bool alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        int index = Current.Selected;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.F1: await ShowHelp(); break;
            case Key.Escape: Notice.IsVisible = false; Stop(); break;
            case Key.Space: PlayPause(); break;
            case Key.L when !ctrl: _editor.Apply(Current with { Loop = !Current.Loop }); break;
            case Key.O or Key.L when ctrl: await OpenFile(); break;
            case Key.S when ctrl: await SaveFile("json"); break;
            case Key.E when ctrl: await EditText(); break;
            case Key.K when ctrl: await Browse(false); break;
            case Key.M when ctrl: await Compare(); break;
            case Key.R when ctrl: await ChooseRhythm(); break;
            case Key.B when ctrl: await Tempo(); break;
            case Key.T when ctrl: await PickKey(); break;
            case Key.OemComma when ctrl: await Settings(); break;
            case Key.Z when ctrl && shift: case Key.Y when ctrl: _editor.Redo(); break;
            case Key.Z when ctrl: _editor.Undo(); break;
            case Key.N when ctrl: _editor.Clear(); break;
            case Key.D when ctrl && index >= 0: Duplicate(index); break;
            case Key.Back or Key.Delete when index >= 0: _editor.Remove(index); break;
            case Key.Left when alt && index > 0: _editor.Move(index, index - 1); break;
            case Key.Right when alt && index >= 0 && index < Current.Steps.Length - 1:
                _editor.Move(index, index + 1); break;
            case Key.Add or Key.OemPlus: Transpose(1); break;
            case Key.Subtract or Key.OemMinus: Transpose(-1); break;
            case >= Key.D1 and <= Key.D7 when !ctrl && !alt: Add(Current.Key.At(e.Key - Key.D0, shift)); break;
            case >= Key.NumPad1 and <= Key.NumPad7 when !ctrl && !alt: Add(Current.Key.At(e.Key - Key.NumPad0, shift)); break;
            default: e.Handled = false; break;
        }
    }

    private static void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        var files = e.DataTransfer.TryGetFiles()?.ToArray();
        if (files is { Length: 1 } && files[0].TryGetLocalPath() is { } path) LoadFile(path);
        else Notify("Перетащите один файл сеанса JSON.", true);
    }

    private async Task OpenFile()
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new()
            {
                Title = "Открыть сеанс «Квинты»",
                FileTypeFilter = [ProjectType],
                AllowMultiple = false
            });
            if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) LoadFile(path);
        }
        catch (Exception ex) { Notify("Не удалось открыть файл. " + ex.Message, true); }
    }

    internal void LoadFile(string path)
    {
        try
        {
            var session = SessionStore.Load(path);
            _fileName = path;
            _editor.Apply(session);
            Notify($"Открыт сеанс «{Path.GetFileName(path)}». Ctrl+Z вернёт прежнюю последовательность.");
        }
        catch (Exception ex) when (IsInputError(ex)) { Notify("Сеанс не загружен. " + ex.Message, true); }
    }

    private async Task SaveFile(string extension)
    {
        if (_exporting) { Notify("Дождитесь окончания экспорта."); return; }
        if (extension != "json" && Current.Steps.IsEmpty) { Notify("Сначала добавьте аккорды."); return; }
        var format = extension switch
        {
            "wav" => new FilePickerFileType("Стереозапись WAV") { Patterns = ["*.wav"] },
            "mid" => new FilePickerFileType("Ноты MIDI") { Patterns = ["*.mid", "*.midi"] },
            _ => ProjectType
        };
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new()
            {
                Title = extension == "json" ? "Сохранить сеанс" : "Экспортировать последовательность",
                SuggestedFileName = _fileName != null ? Path.ChangeExtension(Path.GetFileName(_fileName), extension) :
                    extension == "json" ? "music.kvinta.json" : $"music.{extension}",
                DefaultExtension = extension,
                FileTypeChoices = [format],
                ShowOverwritePrompt = true
            });
            if (file == null) return;
            if (file.TryGetLocalPath() is not { } target) { Notify("Выберите локальный файл.", true); return; }
            var snapshot = Current;
            _exporting = true;
            if (extension == "wav") Notify("Записываю WAV…");
            await Task.Run(() =>
            {
                switch (extension)
                {
                    case "wav": AtomicFile.Write(target, stream => WaveWriter.Write(stream, snapshot)); break;
                    case "mid": AtomicFile.Write(target, stream => MidiWriter.Write(stream, snapshot)); break;
                    default: SessionStore.Save(target, snapshot); break;
                }
            });
            if (extension == "json")
            {
                _fileName = target;
                Title = $"{file.Name} · Квинта";
            }
            Notify($"Сохранено в «{file.Name}»");
        }
        catch (Exception ex) { Notify("Не удалось сохранить файл. " + ex.Message, true); }
        finally { _exporting = false; }
    }
}
