namespace FmEditor.Memory.Scanning;

/// <summary>How the game might store a value that the UI shows on a 1–20 scale.</summary>
public enum ValueScale
{
    /// <summary>Stored as-is (1..20).</summary>
    Direct = 1,
    /// <summary>Stored as 1..100 and shown divided by 5 (older FM versions did this for attributes).</summary>
    Times5 = 5,
}

public readonly record struct WindowHit(long Offset, int Score);

/// <summary>
/// Finds byte windows that contain a given set of 1–20 values in <b>any order</b>.
/// We don't know the internal order of FM's attributes, but we do know the values the
/// game shows for one player, so we look for a small block containing exactly that multiset.
/// </summary>
public sealed class UnorderedValueScanner
{
    private readonly int[] _need = new int[21];   // how many times each display value 1..20 is wanted
    private readonly byte[] _bucket = new byte[256]; // raw byte -> display value (0 = not a candidate)

    public int TargetCount { get; }
    public int WindowSize { get; }
    public ValueScale Scale { get; }

    public UnorderedValueScanner(IReadOnlyCollection<int> displayValues, int windowSize, ValueScale scale)
    {
        if (displayValues.Count == 0) throw new ArgumentException("Need at least one value.", nameof(displayValues));
        if (windowSize < displayValues.Count) throw new ArgumentException("Window smaller than the number of values.", nameof(windowSize));

        foreach (int v in displayValues)
        {
            if (v is < 1 or > 20) throw new ArgumentOutOfRangeException(nameof(displayValues), v, "Values must be 1..20.");
            _need[v]++;
        }

        TargetCount = displayValues.Count;
        WindowSize = windowSize;
        Scale = scale;

        for (int raw = 0; raw < 256; raw++)
            _bucket[raw] = (byte)ToDisplay(raw, scale);
    }

    /// <summary>Converts a stored byte to the value the UI would show, or 0 if it can't be an attribute.</summary>
    public static int ToDisplay(int raw, ValueScale scale) => scale switch
    {
        ValueScale.Direct => raw is >= 1 and <= 20 ? raw : 0,
        ValueScale.Times5 => raw is >= 1 and <= 100 ? Math.Max(1, (raw + 2) / 5) : 0,
        _ => 0,
    };

    /// <summary>Converts a UI value to the byte the game would store for it.</summary>
    public static byte FromDisplay(int display, ValueScale scale) =>
        (byte)(scale == ValueScale.Times5 ? display * 5 : display);

    /// <summary>
    /// Scans every window start in [0, <paramref name="evaluateCount"/>) of <paramref name="data"/>.
    /// <paramref name="data"/> must contain at least evaluateCount + WindowSize - 1 bytes where possible
    /// (shorter is fine at the end of a region). Reports windows scoring at least <paramref name="minScore"/>,
    /// keeping only the best hit within each run of overlapping windows.
    /// </summary>
    public void Scan(ReadOnlySpan<byte> data, long baseOffset, int evaluateCount, int minScore, List<WindowHit> results)
    {
        if (data.Length < WindowSize) return;
        evaluateCount = Math.Min(evaluateCount, data.Length - WindowSize + 1);

        Span<int> have = stackalloc int[21];
        int score = 0;

        // Fill the first window.
        for (int i = 0; i < WindowSize; i++)
            Add(data[i], have, ref score);

        WindowHit? pending = null;
        for (int start = 0; start < evaluateCount; start++)
        {
            if (score >= minScore)
            {
                var hit = new WindowHit(baseOffset + start, score);
                if (pending is { } p && hit.Offset - p.Offset < WindowSize)
                {
                    if (hit.Score > p.Score) pending = hit;
                }
                else
                {
                    if (pending is { } done) results.Add(done);
                    pending = hit;
                }
            }

            // Slide: drop data[start], add data[start + WindowSize].
            int next = start + WindowSize;
            if (next >= data.Length) break;
            Remove(data[start], have, ref score);
            Add(data[next], have, ref score);
        }

        if (pending is { } last) results.Add(last);
    }

    /// <summary>
    /// Finds the shortest run of <paramref name="bytes"/> that still reaches <paramref name="requiredScore"/>.
    /// Real attribute data is packed tightly (14 values in about 14–28 bytes); random bytes that
    /// happen to match are spread over the whole window. A short span therefore means a likely real hit.
    /// </summary>
    public (int Start, int Length) TightestSpan(ReadOnlySpan<byte> bytes, int requiredScore)
    {
        Span<int> have = stackalloc int[21];
        int score = 0, left = 0;
        (int Start, int Length) best = (0, int.MaxValue);

        for (int right = 0; right < bytes.Length; right++)
        {
            Add(bytes[right], have, ref score);
            while (score >= requiredScore)
            {
                int length = right - left + 1;
                if (length < best.Length) best = (left, length);
                Remove(bytes[left], have, ref score);
                left++;
            }
        }
        return best.Length == int.MaxValue ? (0, bytes.Length) : best;
    }

    private void Add(byte raw, Span<int> have, ref int score)
    {
        int d = _bucket[raw];
        if (d == 0) return;
        if (have[d] < _need[d]) score++;
        have[d]++;
    }

    private void Remove(byte raw, Span<int> have, ref int score)
    {
        int d = _bucket[raw];
        if (d == 0) return;
        have[d]--;
        if (have[d] < _need[d]) score--;
    }
}
