using Android.App;
using Android.Content;
using Kvinta.Core.Composition;
using Kvinta.Core.Storage;
using Kvinta.Sound;

namespace Kvinta.Mobile;

public sealed partial class MainActivity
{
    private const int OpenSession = 1, SaveSession = 2, ExportWave = 3, ExportMidi = 4;

    private void PickDocument(int request)
    {
        if (request is ExportWave or ExportMidi && Current.Steps.IsEmpty)
        {
            Notify("Сначала добавьте аккорд.");
            return;
        }
        var (mime, extension) = request switch
        {
            ExportWave => ("audio/wav", "wav"),
            ExportMidi => ("audio/midi", "mid"),
            SaveSession => ("application/json", "json"),
            _ => ("*/*", "json")
        };
        bool open = request == OpenSession;
        var intent = new Intent(open ? Intent.ActionOpenDocument : Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType(mime);
        if (!open) intent.PutExtra(Intent.ExtraTitle, $"Kvinta.{extension}");
        StartActivityForResult(intent, request);
    }

    protected override async void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (resultCode != Result.Ok || data?.Data is not { } path || requestCode is < OpenSession or > ExportMidi) return;
        var resolver = ContentResolver!;
        var snapshot = Current;
        try
        {
            if (requestCode == OpenSession)
            {
                var document = await Task.Run(() =>
                {
                    using var input = resolver.OpenInputStream(path) ?? throw new IOException("Файл недоступен.");
                    return ReadSession(input);
                });
                if (!IsDestroyed) _editor.Apply(document);
                return;
            }
            if (requestCode == ExportWave) Notify("Записываю WAV…");
            await Task.Run(() =>
            {
                using var output = resolver.OpenOutputStream(path, "wt") ?? throw new IOException("Нет доступа к файлу.");
                switch (requestCode)
                {
                    case ExportWave: WaveWriter.Write(output, snapshot); break;
                    case ExportMidi: MidiWriter.Write(output, snapshot); break;
                    default: output.Write(System.Text.Encoding.UTF8.GetBytes(SessionStore.Serialize(snapshot))); break;
                }
            });
            if (!IsDestroyed) Notify("Файл сохранён.");
        }
        catch (Exception ex) { if (!IsDestroyed) Notify($"Ошибка файла. {ex.Message}"); }
    }

    private static Session ReadSession(Stream input)
    {
        const int limit = 128 * 1024;
        var buffer = new byte[limit + 1];
        int length = input.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        if (length > limit) throw new FormatException("Файл сеанса больше 128 КиБ.");
        using var reader = new StreamReader(new MemoryStream(buffer, 0, length));
        return SessionStore.Deserialize(reader.ReadToEnd());
    }
}
