using System.IO;
using System.Text;

namespace GamerDeck.Voice;

/// <summary>Wraps 16 kHz mono 16-bit samples in a WAV file, in memory only.</summary>
public static class Wav
{
    public static byte[] FromSamples(short[] samples)
    {
        int bytes = samples.Length * 2;
        using var stream = new MemoryStream(44 + bytes);
        using var writer = new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + bytes);
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);              // size of this block
        writer.Write((short)1);        // plain PCM
        writer.Write((short)1);        // mono
        writer.Write(16000);           // samples per second
        writer.Write(32000);           // bytes per second
        writer.Write((short)2);        // bytes per sample
        writer.Write((short)16);       // bits per sample
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(bytes);
        foreach (short sample in samples) writer.Write(sample);
        writer.Flush();
        return stream.ToArray();
    }
}
