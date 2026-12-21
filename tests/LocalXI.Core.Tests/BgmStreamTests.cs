using System.Text;
using LocalXI.Core.Audio;

namespace LocalXI.Core.Tests;

public class BgmStreamTests
{
    // A BGMStream header: blocks, loop start, the rate as two halves, channels and samples per block.
    private static byte[] Music(int blocks, int loop, int channels)
    {
        var data = new byte[0x30 + blocks * 9 * channels];
        Encoding.ASCII.GetBytes("BGMStream").CopyTo(data, 0);
        BitConverter.GetBytes(data.Length).CopyTo(data, 0x10);
        BitConverter.GetBytes(blocks).CopyTo(data, 0x18);
        BitConverter.GetBytes(loop).CopyTo(data, 0x1C);
        BitConverter.GetBytes(unchecked((int)0x8EBAC682)).CopyTo(data, 0x20);
        BitConverter.GetBytes(0x7145E5C2).CopyTo(data, 0x24);
        BitConverter.GetBytes(0x30).CopyTo(data, 0x28);
        data[0x2E] = (byte)channels;
        data[0x2F] = 16;
        return data;
    }

    [Fact]
    public void Parse_ReadsTheHeader()
    {
        // The two rate halves add up to 44100 once the overflow is dropped, as in the Viewer's own tracks.
        var music = BgmStream.Parse(Music(blocks: 3, loop: 1, channels: 2));
        Assert.Equal(44100, music.SampleRate);
        Assert.Equal(2, music.Channels);
        Assert.Equal(16, music.BlockSize);
        Assert.Equal(3, music.Blocks);
        Assert.Equal(1, music.LoopBlock);
    }

    [Fact]
    public void Parse_RefusesSoundEffects()
    {
        var data = Music(blocks: 1, loop: 0, channels: 1);
        Encoding.ASCII.GetBytes("SeWave\0\0\0").CopyTo(data, 0);
        Assert.Throws<InvalidDataException>(() => BgmStream.Parse(data));
    }

    [Fact]
    public void ReadBlock_DecodesEachChannelAndLoops()
    {
        var data = Music(blocks: 2, loop: 1, channels: 2);
        // Block 0: left gets nibble 1 at shift 0 (4096), right gets nibble -1 at shift 4 (-256).
        data[0x30] = 0x00;
        data[0x31] = 0x01;
        data[0x39] = 0x04;
        data[0x3A] = 0x0F;

        var music = BgmStream.Parse(data);
        var block = new short[32];
        Assert.True(music.ReadBlock(block));
        Assert.Equal(4096, block[0]);
        Assert.Equal(-256, block[1]);
        Assert.True(music.ReadBlock(block));
        Assert.False(music.ReadBlock(block));
        Assert.True(music.IsFinished);

        music.Loop();
        Assert.False(music.IsFinished);
        Assert.True(music.ReadBlock(block));
    }
}
