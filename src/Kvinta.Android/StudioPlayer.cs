using Android.Media;
using Kvinta.Core.Composition;
using Kvinta.Sound;

namespace Kvinta.Mobile;

// The audio worker owns the track for its entire lifetime, including pause and cleanup.
internal sealed class StudioPlayer
{
    private CancellationTokenSource? _active;
    private volatile bool _paused;
    public bool Paused => _paused;
    public bool Playing { get; private set; }

    public void Stop()
    {
        _active?.Cancel();
        _active = null;
        Playing = false;
        _paused = false;
    }

    public void TogglePause() => _paused = !_paused;

    public async Task StartAsync(Session session, bool preview, Action<int> progress)
    {
        Stop();
        using var active = new CancellationTokenSource();
        _active = active;
        Playing = !preview;
        try
        {
            await Task.Run(() => Stream(session, active.Token, progress));
        }
        finally
        {
            if (_active == active) Stop();
        }
    }

    private void Stream(Session session, CancellationToken token, Action<int> progress)
    {
        const int rate = AudioRenderer.Rate;
        const int bytes = AudioRenderer.BytesPerFrame;
        int minimum = AudioTrack.GetMinBufferSize(rate, ChannelOut.Stereo, Encoding.Pcm16bit);
        using var attributes = new AudioAttributes.Builder()!
            .SetUsage(AudioUsageKind.Media)!.SetContentType(AudioContentType.Music)!.Build();
        using var format = new AudioFormat.Builder()!
            .SetEncoding(Encoding.Pcm16bit)!.SetSampleRate(rate)!.SetChannelMask(ChannelOut.Stereo)!.Build();
        using var track = new AudioTrack.Builder()!.SetAudioAttributes(attributes!)!.SetAudioFormat(format!)!
            .SetBufferSizeInBytes(Math.Max(minimum, AudioRenderer.BlockFrames * bytes * 2))!
            .SetTransferMode(AudioTrackMode.Stream)!.Build()!;
        var arrangement = new Arrangement(session);
        var renderer = new AudioRenderer(arrangement);
        byte[] buffer = new byte[AudioRenderer.BlockFrames * bytes];
        int last = -1;
        track.Play();
        try
        {
            while (!token.IsCancellationRequested)
            {
                if (_paused)
                {
                    track.Pause();
                    while (_paused && !token.IsCancellationRequested) Thread.Sleep(15);
                    if (token.IsCancellationRequested) break;
                    track.Play();
                }

                // Account for bytes still queued to the mixer when highlighting a chord.
                int head = track.PlaybackHeadPosition & int.MaxValue;
                if (!session.Loop && head >= renderer.Length) break;
                int step = arrangement.StepAtFrame(head % renderer.Length);
                if (step != last)
                {
                    progress(step);
                    last = step;
                }
                int count = renderer.Read(buffer);
                if (count == 0)
                {
                    if (session.Loop) renderer = new AudioRenderer(arrangement);
                    else Thread.Sleep(10);
                    continue;
                }
                for (int offset = 0; offset < count && !token.IsCancellationRequested;)
                {
                    int written = track.Write(buffer, offset, count - offset);
                    if (written <= 0) throw new IOException("Аудиовыход недоступен.");
                    offset += written;
                }
            }
        }
        finally
        {
            track.Pause();
            track.Flush();
            track.Release();
        }
    }
}
