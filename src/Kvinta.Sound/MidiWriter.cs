using System.Buffers.Binary;
using Kvinta.Core.Composition;

namespace Kvinta.Sound;

public static class MidiWriter
{
    /// <summary>Standard MIDI file, format 0. Notes start on channel one.</summary>
    public static void Write(Stream destination, Session session)
    {
        var arrangement = new Arrangement(session);
        using var track = new MemoryStream();
        int tempo = (int)Math.Round(60_000_000.0 / session.Bpm);
        track.Write([0, 0xff, 0x51, 3, (byte)(tempo >> 16), (byte)(tempo >> 8), (byte)tempo]);
        track.Write([0, 0xff, 0x58, 4, (byte)session.Rhythm.BeatsPerBar(), 2, 24, 8]);
        track.Write([0, 0xff, 0x59, 2, (byte)session.Key.Signature, (byte)(session.Key.Minor ? 1 : 0)]);
        byte program = session.Instrument switch
        {
            Instrument.Guitar => 24,
            Instrument.Electric => 4,
            Instrument.Pad => 89,
            _ => 0
        };
        track.Write([0, 0xc0, program]);
        var events = arrangement.Notes.SelectMany(n => new[]
        {
            (Tick: n.Start, On: true, Note: n),
            (Tick: n.End, On: false, Note: n)
        }).OrderBy(e => e.Tick).ThenBy(e => e.On);
        int last = 0;
        foreach (var e in events)
        {
            WriteDelta(track, e.Tick - last);
            track.Write([(byte)(e.On ? 0x90 : 0x80), (byte)e.Note.Midi, (byte)(e.On ? e.Note.Velocity : 0)]);
            last = e.Tick;
        }
        WriteDelta(track, arrangement.Ticks - last);
        track.Write([0xff, 0x2f, 0]);

        destination.Write("MThd"u8);
        Span<byte> header = stackalloc byte[10];
        BinaryPrimitives.WriteInt32BigEndian(header, 6);
        BinaryPrimitives.WriteInt16BigEndian(header[4..], 0);
        BinaryPrimitives.WriteInt16BigEndian(header[6..], 1);
        BinaryPrimitives.WriteInt16BigEndian(header[8..], Arrangement.TicksPerBeat);
        destination.Write(header);
        destination.Write("MTrk"u8);
        BinaryPrimitives.WriteInt32BigEndian(header, (int)track.Length);
        destination.Write(header[..4]);
        track.Position = 0;
        track.CopyTo(destination);
    }

    private static void WriteDelta(Stream track, int ticks)
    {
        Span<byte> bytes = stackalloc byte[4];
        int i = bytes.Length - 1;
        bytes[i] = (byte)(ticks & 127);
        while ((ticks >>= 7) != 0) bytes[--i] = (byte)((ticks & 127) | 128);
        track.Write(bytes[i..]);
    }
}
