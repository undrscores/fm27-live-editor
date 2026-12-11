using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>Thrown instead of writing when an address no longer holds the object it was opened for.</summary>
public sealed class StaleObjectException() : InvalidOperationException(
    "The game has moved or replaced this item (another save loaded?), so nothing was written. Click Attach again.");

/// <summary>
/// Game objects are reused when a save is loaded, so an address remembered earlier can hold somebody else later.
/// This wraps <see cref="IMemory"/>, remembers the bytes that identify one object (class pointer, ID, name pointers)
/// and checks them again before every write.
/// </summary>
public sealed class ObjectGuard : IMemory
{
    private readonly IMemory _memory;
    private readonly Func<bool> _stillThere;

    public ObjectGuard(IMemory memory, Func<bool> stillThere)
    {
        _memory = memory;
        _stillThere = stillThere;
    }

    /// <summary>Guards writes with the current contents of the 8 bytes at each of <paramref name="addresses"/>.</summary>
    public static ObjectGuard Remember(IMemory memory, params nint[] addresses)
    {
        var expected = addresses.Select(a => Peek(memory, a)).ToArray();
        return new ObjectGuard(memory, () =>
        {
            for (int i = 0; i < addresses.Length; i++)
                if (expected[i] is not { } value || Peek(memory, addresses[i]) != value) return false;
            return true;
        });
    }

    private static long? Peek(IMemory memory, nint address)
    {
        Span<byte> bytes = stackalloc byte[8];
        return memory.TryReadBytes(address, bytes) ? BitConverter.ToInt64(bytes) : null;
    }

    public bool IsCurrent => _stillThere();

    public bool TryReadBytes(nint address, Span<byte> buffer) => _memory.TryReadBytes(address, buffer);

    public bool TryWriteBytes(nint address, ReadOnlySpan<byte> data)
    {
        if (!IsCurrent) throw new StaleObjectException();
        (_memory as WriteJournal)?.Record(this, address, data);
        return _memory.TryWriteBytes(address, data);
    }
}
