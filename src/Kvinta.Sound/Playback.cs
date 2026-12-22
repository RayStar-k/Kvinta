using Kvinta.Core.Composition;
using SDL3;

namespace Kvinta.Sound;

public interface IAudioOutput : IDisposable
{
    int QueuedBytes { get; }
    void Open();
    void Queue(byte[] data, int length);
    void Flush();
    void SetVolume(int percent);
    void SetPaused(bool paused);
    void Clear();
}

public enum PlaybackState { Stopped, Playing, Paused }

/// <summary>Call Pump at least every 100 ms. Progress follows audio consumed by the device.</summary>
public sealed class Playback(IAudioOutput? output = null) : IDisposable
{
    private readonly IAudioOutput _output = output ?? new SdlOutput();
    private readonly byte[] _buffer = new byte[AudioRenderer.BlockFrames * AudioRenderer.BytesPerFrame];
    private AudioRenderer? _renderer;
    private bool _flushed;
    private long _submitted;
    public PlaybackState State { get; private set; }
    public bool Loop { get; set; }
    public int Step { get; private set; } = -1;
    public double Progress { get; private set; }
    public TimeSpan Elapsed { get; private set; }

    public void Start(Session session, int volume)
    {
        Stop();
        var arrangement = new Arrangement(session);
        _output.Open();
        _output.SetVolume(volume);
        _renderer = new AudioRenderer(arrangement);
        _submitted = 0;
        _flushed = false;
        Loop = session.Loop;
        State = PlaybackState.Playing;
        Pump();
        _output.SetPaused(false);
    }

    public void SetVolume(int percent) => _output.SetVolume(percent);

    public void TogglePause()
    {
        if (State == PlaybackState.Stopped) return;
        bool pause = State == PlaybackState.Playing;
        _output.SetPaused(pause);
        State = pause ? PlaybackState.Paused : PlaybackState.Playing;
    }

    public void Pump()
    {
        if (_renderer == null || State != PlaybackState.Playing) return;
        const int stride = AudioRenderer.BytesPerFrame;
        int queued = _output.QueuedBytes;
        long heard = _submitted - queued / stride;
        if (_flushed && queued == 0 && !Loop)
        {
            Stop();
            return;
        }

        int frame = (int)(heard % _renderer.Length);
        Step = _renderer.Arrangement.StepAtFrame(frame);
        Progress = (double)frame / _renderer.Length;
        Elapsed = TimeSpan.FromSeconds((double)frame / AudioRenderer.Rate);

        while (queued < AudioRenderer.Rate * stride / 5)
        {
            int length = _renderer.Read(_buffer);
            if (length == 0)
            {
                if (Loop)
                {
                    _renderer = new AudioRenderer(_renderer.Arrangement);
                    _flushed = false;
                    continue;
                }
                if (!_flushed) _output.Flush();
                _flushed = true;
                break;
            }
            _output.Queue(_buffer, length);
            _submitted += length / stride;
            queued += length;
        }
    }

    public void Stop()
    {
        if (State != PlaybackState.Stopped) _output.Clear();
        State = PlaybackState.Stopped;
        _renderer = null;
        Step = -1;
        Progress = 0;
        Elapsed = TimeSpan.Zero;
    }

    public void Dispose()
    {
        Stop();
        _output.Dispose();
    }
}

internal sealed class SdlOutput : IAudioOutput
{
    private nint _stream;
    private bool _initialized;

    public void Open()
    {
        if (_stream != 0) return;
        try
        {
            if (!_initialized)
            {
                Check(SDL.InitSubSystem(SDL.InitFlags.Audio));
                _initialized = true;
            }
            var spec = new SDL.AudioSpec { Format = SDL.AudioFormat.AudioS16LE, Channels = 2, Freq = AudioRenderer.Rate };
            _stream = SDL.OpenAudioDeviceStream(SDL.AudioDeviceDefaultPlayback, in spec, null, 0);
            Check(_stream != 0);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or TypeInitializationException)
        {
            throw new InvalidOperationException("Не удалось загрузить SDL3. Проверьте комплектность сборки.", ex);
        }
    }

    public int QueuedBytes
    {
        get
        {
            int count = SDL.GetAudioStreamQueued(_stream);
            Check(count >= 0);
            return count;
        }
    }

    public void Queue(byte[] data, int length) => Check(SDL.PutAudioStreamData(_stream, data, length));
    public void Flush() => Check(SDL.FlushAudioStream(_stream));
    public void SetVolume(int percent)
    {
        if (_stream != 0) Check(SDL.SetAudioStreamGain(_stream, Math.Clamp(percent, 0, 100) / 100f));
    }

    public void SetPaused(bool paused) =>
        Check(paused ? SDL.PauseAudioStreamDevice(_stream) : SDL.ResumeAudioStreamDevice(_stream));

    public void Clear()
    {
        if (_stream == 0) return;
        SDL.PauseAudioStreamDevice(_stream);
        SDL.ClearAudioStream(_stream);
    }

    private static void Check(bool success)
    {
        if (!success) throw new InvalidOperationException("Звук недоступен. " + SDL.GetError());
    }

    public void Dispose()
    {
        if (_stream != 0) SDL.DestroyAudioStream(_stream);
        if (_initialized) SDL.QuitSubSystem(SDL.InitFlags.Audio);
        _initialized = false;
        _stream = 0;
    }
}
