using System.Text;

namespace LocalXI.Core.Audio;

/// <summary>
/// A piece of music in Square Enix's BGMStream format (.bgw), as the PlayOnline Viewer and FINAL FANTASY XI keep it.
/// The same 4-bit ADPCM blocks as a <see cref="SeWave"/>, behind a slightly longer header: "BGMStream", the file size,
/// an id, the number of blocks, the loop start in blocks, the sample rate split into two numbers that add up to it,
/// the header size, then (at 0x2E) the channel count and samples per block.
/// <para>
/// A track runs to several minutes, so it is decoded a block at a time as it plays rather than all at once.
/// </para>
/// </summary>
public sealed class BgmStream
{
    private const int HeaderSize = 0x30;

    private readonly byte[] _data;
    private readonly int _bytesPerBlock;
    private readonly int[] _last;
    private int _block;

    private BgmStream(byte[] data, int blocks, int loopBlock, int rate, int channels, int blockSize)
    {
        _data = data;
        Blocks = blocks;
        LoopBlock = loopBlock;
        SampleRate = rate;
        Channels = channels;
        BlockSize = blockSize;
        _bytesPerBlock = (1 + blockSize / 2) * channels;
        _last = new int[channels * 2];
    }

    public int SampleRate { get; }
    public int Channels { get; }

    /// <summary>Samples per channel in each block.</summary>
    public int BlockSize { get; }

    public int Blocks { get; }

    /// <summary>The block the music loops back to, as the game repeats it.</summary>
    public int LoopBlock { get; }

    public TimeSpan Duration => TimeSpan.FromSeconds((double)Blocks * BlockSize / SampleRate);

    public bool IsFinished => _block >= Blocks;

    public static BgmStream Load(string path) => Parse(File.ReadAllBytes(path));

    public static BgmStream Parse(byte[] data)
    {
        if (data.Length < HeaderSize || Encoding.ASCII.GetString(data, 0, 9) != "BGMStream")
        {
            throw new InvalidDataException("Not a BGMStream music file.");
        }

        var blocks = BitConverter.ToInt32(data, 0x18);
        var loop = BitConverter.ToInt32(data, 0x1C);
        var rate = (int)unchecked((uint)BitConverter.ToInt32(data, 0x20) + (uint)BitConverter.ToInt32(data, 0x24));
        int channels = data[0x2E];
        int blockSize = data[0x2F];
        if (channels is < 1 or > 2 || blockSize == 0 || blocks < 0 || rate is < 8000 or > 96000)
        {
            throw new InvalidDataException("The music file's header isn't one LocalXI can read.");
        }

        var bytesPerBlock = (1 + blockSize / 2) * channels;
        blocks = Math.Min(blocks, (data.Length - HeaderSize) / bytesPerBlock);
        return new BgmStream(data, blocks, Math.Clamp(loop, 0, Math.Max(blocks - 1, 0)), rate, channels, blockSize);
    }

    /// <summary>Goes back to the loop point, as the game does when the music reaches its end.</summary>
    public void Loop() => _block = LoopBlock;

    /// <summary>
    /// Decodes the next block into <paramref name="output"/> (BlockSize × Channels interleaved samples). Returns false
    /// at the end of the music.
    /// </summary>
    public bool ReadBlock(Span<short> output)
    {
        if (IsFinished)
        {
            return false;
        }

        SeWave.DecodeBlock(_data.AsSpan(HeaderSize + _block * _bytesPerBlock, _bytesPerBlock), Channels, BlockSize, _last, output);
        _block++;
        return true;
    }
}
