using System.Text;
using LocalXI.Core.Audio;

namespace LocalXI.Core.Tests;

public class SeWaveTests
{
    // A SeWave header: format, blocks, loop start, the rate as two halves, channels and samples per block.
    private static byte[] Header(int format, int blocks, int loop, int channels, int blockSize, int bodyLength)
    {
        var data = new byte[0x30 + bodyLength];
        Encoding.ASCII.GetBytes("SeWave").CopyTo(data, 0);
        BitConverter.GetBytes(data.Length).CopyTo(data, 0x08);
        BitConverter.GetBytes(format).CopyTo(data, 0x0C);
        BitConverter.GetBytes(blocks).CopyTo(data, 0x14);
        BitConverter.GetBytes(loop).CopyTo(data, 0x18);
        BitConverter.GetBytes(24000).CopyTo(data, 0x1C);
        BitConverter.GetBytes(24000).CopyTo(data, 0x20);
        data[0x2A] = (byte)channels;
        data[0x2B] = (byte)blockSize;
        return data;
    }

    [Fact]
    public void Parse_RefusesOtherFiles()
    {
        Assert.Throws<InvalidDataException>(() => SeWave.Parse(new byte[64]));
    }

    [Fact]
    public void Parse_DecodesAdpcmBlocks()
    {
        // One mono block: filter 0, shift 4; the nibbles 1, then -1 (0xF), repeated.
        var data = Header(format: 0, blocks: 1, loop: -1, channels: 1, blockSize: 16, bodyLength: 9);
        data[0x30] = 0x04;
        for (var i = 0; i < 8; i++)
        {
            data[0x31 + i] = 0xF1;
        }

        var wave = SeWave.Parse(data);
        Assert.Equal(48000, wave.SampleRate);
        Assert.Equal(16, wave.Frames);
        Assert.Null(wave.LoopStartFrame);
        Assert.Equal(256, wave.Samples[0]);
        Assert.Equal(-256, wave.Samples[1]);
    }

    [Fact]
    public void Parse_UsesThePreviousSamplesToPredict()
    {
        // Filter 1 adds 240/256 of the sample before: 4096, then 4096 * 240 / 256 = 3840 with a zero nibble.
        var data = Header(format: 0, blocks: 1, loop: 0, channels: 1, blockSize: 16, bodyLength: 9);
        data[0x30] = 0x10;
        data[0x31] = 0x01;

        var wave = SeWave.Parse(data);
        Assert.Equal(4096, wave.Samples[0]);
        Assert.Equal(3840, wave.Samples[1]);
        Assert.Equal(0, wave.LoopStartFrame);
    }

    [Fact]
    public void ToWav_WritesAPcmHeader()
    {
        var data = Header(format: 0, blocks: 2, loop: 1, channels: 2, blockSize: 16, bodyLength: 36);
        var wav = SeWave.Parse(data).ToWav();
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal(2, BitConverter.ToInt16(wav, 22));
        Assert.Equal(48000, BitConverter.ToInt32(wav, 24));
        Assert.Equal(44 + 32 * 2 * 2, wav.Length);
    }
}
