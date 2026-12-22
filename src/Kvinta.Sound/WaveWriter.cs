using System.Text;
using Kvinta.Core.Composition;

namespace Kvinta.Sound;

public static class WaveWriter
{
    public static void Write(Stream destination, Session session, CancellationToken cancellation = default)
    {
        var renderer = new AudioRenderer(new Arrangement(session));
        const int stride = AudioRenderer.BytesPerFrame;
        int dataLength = renderer.Length * stride;
        using var writer = new BinaryWriter(destination, Encoding.UTF8, leaveOpen: true);
        writer.Write("RIFF"u8);
        writer.Write(36 + dataLength);
        writer.Write("WAVEfmt "u8);
        writer.Write(16); // PCM chunk
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(AudioRenderer.Rate);
        writer.Write(AudioRenderer.Rate * stride);
        writer.Write((short)stride);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataLength);
        var buffer = new byte[AudioRenderer.BlockFrames * stride];
        int length;
        while ((length = renderer.Read(buffer)) != 0)
        {
            cancellation.ThrowIfCancellationRequested();
            writer.Write(buffer, 0, length);
        }
    }
}
