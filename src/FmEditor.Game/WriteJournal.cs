using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>
/// Remembers what each edit replaced, so the last one can be undone. Writes close together (a slider drag, a quick
/// action, a mass edit) count as one step. Reads and writes pass straight through to the game.
/// </summary>
public sealed class WriteJournal : IMemory
{
    private const int GapMilliseconds = 700;
    private const int MaxSteps = 100;

    private sealed record Entry(ObjectGuard Guard, nint Address, byte[] Old);

    private readonly IMemory _memory;
    private readonly Func<long> _clock;
    private readonly List<List<Entry>> _steps = [];
    private long _lastWrite;
    private bool _undoing;

    public WriteJournal(IMemory memory, Func<long>? clock = null)
    {
        _memory = memory;
        _clock = clock ?? (() => Environment.TickCount64);
    }

    public bool TryReadBytes(nint address, Span<byte> buffer) => _memory.TryReadBytes(address, buffer);

    public bool TryWriteBytes(nint address, ReadOnlySpan<byte> data) => _memory.TryWriteBytes(address, data);

    /// <summary>Called by <see cref="ObjectGuard"/> just before it writes.</summary>
    internal void Record(ObjectGuard guard, nint address, ReadOnlySpan<byte> data)
    {
        lock (_steps)
        {
            if (_undoing) return;
            var old = new byte[data.Length];
            if (!_memory.TryReadBytes(address, old) || data.SequenceEqual(old)) return;

            long now = _clock();
            if (_steps.Count == 0 || now - _lastWrite > GapMilliseconds) _steps.Add([]);
            if (_steps.Count > MaxSteps) _steps.RemoveAt(0);
            _lastWrite = now;
            _steps[^1].Add(new Entry(guard, address, old));
        }
    }

    /// <summary>
    /// Puts back everything the last step replaced. Returns how many values were restored and how many could not be
    /// (their object is gone); (0, 0) means there was nothing to undo.
    /// </summary>
    public (int Restored, int Failed) Undo()
    {
        lock (_steps)
        {
            if (_steps.Count == 0) return (0, 0);
            var step = _steps[^1];
            _steps.RemoveAt(_steps.Count - 1);

            int restored = 0, failed = 0;
            _undoing = true;
            try
            {
                for (int i = step.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        if (step[i].Guard.TryWriteBytes(step[i].Address, step[i].Old)) restored++;
                        else failed++;
                    }
                    catch (StaleObjectException) { failed++; }
                }
            }
            finally
            {
                _undoing = false;
            }
            return (restored, failed);
        }
    }
}
