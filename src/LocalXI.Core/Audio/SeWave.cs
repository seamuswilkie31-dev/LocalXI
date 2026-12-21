using System.Text;

namespace LocalXI.Core.Audio;

/// <summary>
/// A sound effect in Square Enix's SeWave format (.spw), as the PlayOnline Viewer and FINAL FANTASY XI keep them.
/// <para>
/// A 48-byte header ("SeWave", the file size, the sample format, an id, the number of sample blocks, the loop start in
/// blocks or -1, the sample rate split into two numbers that add up to it, then the channel count and samples per
/// block), followed by the blocks. Format 0 is 4-bit ADPCM in the PlayStation style: each block holds, for each
/// channel, a byte with the filter (high nibble) and shift (low nibble) and then 16 samples in 8 bytes, low nibble
/// first. Format 1 is plain 16-bit PCM.
/// </para>
/// </summary>
public sealed class SeWave
{
    private const int HeaderSize = 0x30;

    // Prediction filters (in 1/256ths): the sample before, and the one before that.
    private static readonly int[] Filter0 = [0, 240, 460, 392, 488];
    private static readonly int[] Filter1 = [0, 0, -208, -220, -240];

    public required int SampleRate { get; init; }
    public required int Channels { get; init; }

    /// <summary>16-bit samples, channels interleaved.</summary>
    public required short[] Samples { get; init; }

    /// <summary>The frame the sound loops back to when it reaches its end, or null when it plays once.</summary>
    public int? LoopStartFrame { get; init; }

    public int Frames => Samples.Length / Channels;

    public TimeSpan Duration => TimeSpan.FromSeconds((double)Frames / SampleRate);

    public static SeWave Load(string path) => Parse(File.ReadAllBytes(path));

    public static SeWave Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderSize || Encoding.ASCII.GetString(data[..6]) != "SeWave")
        {
            throw new InvalidDataException("Not a SeWave sound file.");
        }

        var format = BitConverter.ToInt32(data[0x0C..]);
        var blocks = BitConverter.ToInt32(data[0x14..]);
        var loop = BitConverter.ToInt32(data[0x18..]);
        var rate = (int)unchecked((uint)BitConverter.ToInt32(data[0x1C..]) + (uint)BitConverter.ToInt32(data[0x20..]));
        int channels = data[0x2A];
        int blockSize = data[0x2B];
        if (channels is < 1 or > 2 || blockSize == 0 || blocks < 0 || rate is < 8000 or > 96000)
        {
            throw new InvalidDataException("The sound file's header isn't one LocalXI can read.");
        }

        var body = data[HeaderSize..];
        return format switch
        {
            0 => DecodeAdpcm(body, blocks, blockSize, channels, rate, loop),
            1 => DecodePcm(body, channels, rate, loop, blockSize),
            _ => throw new InvalidDataException($"Sound format {format} isn't supported."),
        };
    }

    private static SeWave DecodeAdpcm(ReadOnlySpan<byte> body, int blocks, int blockSize, int channels, int rate, int loop)
    {
        var bytesPerChannel = 1 + blockSize / 2;
        var bytesPerBlock = bytesPerChannel * channels;
        blocks = Math.Min(blocks, body.Length / bytesPerBlock);

        var samples = new short[blocks * blockSize * channels];
        var last = new int[channels * 2];
        for (var block = 0; block < blocks; block++)
        {
            DecodeBlock(body.Slice(block * bytesPerBlock, bytesPerBlock), channels, blockSize, last,
                samples.AsSpan(block * blockSize * channels, blockSize * channels));
        }

        return new SeWave
        {
            SampleRate = rate,
            Channels = channels,
            Samples = samples,
            LoopStartFrame = loop >= 0 && loop < blocks ? loop * blockSize : null,
        };
    }

    /// <summary>
    /// Decodes one ADPCM block (every channel's part of it) into interleaved samples. <paramref name="last"/> holds each
    /// channel's two previous samples, carried from block to block.
    /// </summary>
    internal static void DecodeBlock(ReadOnlySpan<byte> block, int channels, int blockSize, int[] last, Span<short> output)
    {
        var bytesPerChannel = 1 + blockSize / 2;
        for (var channel = 0; channel < channels; channel++)
        {
            var start = channel * bytesPerChannel;
            var header = block[start];
            var shift = header & 0x0F;
            var filter = Math.Min(header >> 4, Filter0.Length - 1);
            for (var i = 0; i < blockSize; i++)
            {
                var nibble = (block[start + 1 + i / 2] >> (i % 2 * 4)) & 0x0F;
                var value = (short)(nibble << 12) >> shift;
                value += (last[channel * 2] * Filter0[filter] + last[channel * 2 + 1] * Filter1[filter]) >> 8;
                value = Math.Clamp(value, short.MinValue, short.MaxValue);
                last[channel * 2 + 1] = last[channel * 2];
                last[channel * 2] = value;
                output[i * channels + channel] = (short)value;
            }
        }
    }

    private static SeWave DecodePcm(ReadOnlySpan<byte> body, int channels, int rate, int loop, int blockSize)
    {
        var samples = new short[body.Length / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = BitConverter.ToInt16(body[(i * 2)..]);
        }

        var frames = samples.Length / channels;
        return new SeWave
        {
            SampleRate = rate,
            Channels = channels,
            Samples = samples,
            LoopStartFrame = loop >= 0 && loop * blockSize < frames ? loop * blockSize : null,
        };
    }

    /// <summary>The sound as a 16-bit PCM WAV file.</summary>
    public byte[] ToWav()
    {
        using var stream = new MemoryStream(44 + Samples.Length * 2);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + Samples.Length * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)Channels);
        writer.Write(SampleRate);
        writer.Write(SampleRate * Channels * 2);
        writer.Write((short)(Channels * 2));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(Samples.Length * 2);
        foreach (var sample in Samples)
        {
            writer.Write(sample);
        }

        return stream.ToArray();
    }
}
