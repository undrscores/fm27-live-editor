using FmEditor.Memory.Scanning;
using Xunit;

namespace FmEditor.Tests;

public class UnorderedValueScannerTests
{
    private static readonly int[] Attributes = [14, 12, 17, 9, 11, 15, 13, 16, 10, 8];

    private static byte[] Noise(int length, int seed = 42)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    [Theory]
    [InlineData(ValueScale.Direct)]
    [InlineData(ValueScale.Times5)]
    public void Finds_shuffled_values_embedded_in_noise(ValueScale scale)
    {
        var data = Noise(100_000);
        // Store the values in a different order than we search for them, with gaps between.
        int[] shuffled = [9, 17, 8, 14, 16, 10, 12, 13, 15, 11];
        const int at = 54_321;
        for (int i = 0; i < shuffled.Length; i++)
            data[at + i * 2] = UnorderedValueScanner.FromDisplay(shuffled[i], scale);

        var scanner = new UnorderedValueScanner(Attributes, windowSize: 32, scale);
        var hits = new List<WindowHit>();
        scanner.Scan(data, baseOffset: 0x1000, data.Length, minScore: Attributes.Length, hits);

        Assert.Contains(hits, h => h.Score == Attributes.Length && h.Offset <= 0x1000 + at && h.Offset + 32 > 0x1000 + at);
    }

    [Fact]
    public void Times5_tolerates_rounding()
    {
        Assert.Equal(14, UnorderedValueScanner.ToDisplay(70, ValueScale.Times5));
        Assert.Equal(14, UnorderedValueScanner.ToDisplay(72, ValueScale.Times5));
        Assert.Equal(1, UnorderedValueScanner.ToDisplay(1, ValueScale.Times5));
        Assert.Equal(0, UnorderedValueScanner.ToDisplay(0, ValueScale.Times5));
        Assert.Equal(0, UnorderedValueScanner.ToDisplay(150, ValueScale.Times5));
    }

    [Fact]
    public void Each_value_only_counts_as_often_as_requested()
    {
        // Ten copies of 14 should score 1, not 10, when we only ask for one 14.
        var data = Enumerable.Repeat((byte)14, 10).ToArray();
        var scanner = new UnorderedValueScanner([14, 15], windowSize: 10, ValueScale.Direct);
        var hits = new List<WindowHit>();
        scanner.Scan(data, 0, data.Length, minScore: 1, hits);

        Assert.Single(hits);
        Assert.Equal(1, hits[0].Score);
    }

    [Fact]
    public void Tightest_span_is_the_packed_block_not_the_whole_window()
    {
        var data = new byte[64];
        // Two stray matching values far apart, then the real packed block at 40..49.
        data[2] = 14; data[20] = 12;
        for (int i = 0; i < Attributes.Length; i++) data[40 + i] = (byte)Attributes[i];

        var scanner = new UnorderedValueScanner(Attributes, windowSize: 64, ValueScale.Direct);
        var (start, length) = scanner.TightestSpan(data, Attributes.Length);

        Assert.Equal(40, start);
        Assert.Equal(Attributes.Length, length);
    }

    [Fact]
    public void Overlapping_hits_are_merged_into_one()
    {
        var data = new byte[200];
        for (int i = 0; i < Attributes.Length; i++) data[100 + i] = (byte)Attributes[i];

        var scanner = new UnorderedValueScanner(Attributes, windowSize: 24, ValueScale.Direct);
        var hits = new List<WindowHit>();
        scanner.Scan(data, 0, data.Length, minScore: Attributes.Length, hits);

        Assert.Single(hits);
    }
}
