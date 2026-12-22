using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kvinta.Core.Composition;
using Kvinta.Core.Theory;

namespace Kvinta.Core.Storage;

public enum Appearance { Dark, Light }

public sealed record Preferences(Appearance Theme = Appearance.Dark, int Volume = 78,
    bool Audition = true, bool Solfege = false, bool ShowDegrees = true);

public static class SessionStore
{
    private sealed record FileModel(int Version, string Key, string[] Chords, int Selected,
        int Bpm, Instrument Instrument, Rhythm Rhythm, bool Loop);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static string Serialize(Session session)
    {
        session.Validate();
        var data = new FileModel(1, session.Key.ToString(), session.Steps.Select(s => s.Format(session.Key)).ToArray(),
            session.Selected, session.Bpm, session.Instrument, session.Rhythm, session.Loop);
        return JsonSerializer.Serialize(data, Options);
    }

    public static Session Deserialize(string json)
    {
        var data = ReadJson<FileModel>(json);
        if (data.Version != 1) throw new FormatException("Нужен файл сеанса «Квинты» версии 1.");
        if (data.Chords is null || data.Chords.Length > Session.MaxSteps ||
            Array.Exists(data.Chords, string.IsNullOrWhiteSpace) || string.IsNullOrWhiteSpace(data.Key))
            throw new FormatException("Проверьте тональность и список аккордов в файле.");
        return new Session(MusicalKey.Parse(data.Key), [.. data.Chords.Select(Step.Parse)],
            data.Selected, data.Bpm, data.Instrument, data.Rhythm, data.Loop).Validate();
    }

    public static Session Load(string path) => Deserialize(ReadText(path));

    public static void Save(string path, Session session) => AtomicFile.WriteText(path, Serialize(session));

    public static Preferences LoadPreferences(string path)
    {
        if (!File.Exists(path)) return new Preferences();
        var settings = ReadJson<Preferences>(ReadText(path));
        if (settings.Volume is < 0 or > 100 || !Enum.IsDefined(settings.Theme))
            throw new FormatException("Некорректные настройки приложения.");
        return settings;
    }

    public static void SavePreferences(string path, Preferences preferences) =>
        AtomicFile.WriteText(path, JsonSerializer.Serialize(preferences, Options));

    private static string ReadText(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > 128 * 1024) throw new FormatException("Файл сеанса больше 128 КиБ.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static T ReadJson<T>(string text) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(text, Options)
                ?? throw new FormatException("Пустой файл JSON.");
        }
        catch (JsonException ex)
        {
            throw new FormatException($"Не удалось прочитать JSON. Проверьте строку {ex.LineNumber + 1}.", ex);
        }
    }
}

public static class AtomicFile
{
    public static void WriteText(string path, string content) =>
        Write(path, stream => stream.Write(Encoding.UTF8.GetBytes(content)));

    // Complete the replacement in the destination directory, keeping the old file on failure.
    public static void Write(string path, Action<Stream> write)
    {
        string target = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(target)!, $".kvinta-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                write(stream);
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
