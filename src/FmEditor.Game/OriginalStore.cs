namespace FmEditor.Game;

/// <summary>
/// Remembers how each opened item looked before it was first edited, for "Revert changes". Belongs to one attach:
/// clear it when detaching, because the same address can hold a different item in another save.
/// </summary>
public sealed class OriginalStore
{
    private readonly Dictionary<nint, Action> _restore = new();

    /// <summary>Takes the snapshot only the first time an item is seen.</summary>
    public void Remember(nint address, Func<Action> snapshot)
    {
        lock (_restore)
            if (!_restore.ContainsKey(address)) _restore[address] = snapshot();
    }

    /// <summary>Puts the item back. Does nothing if it was never remembered.</summary>
    public void Revert(nint address)
    {
        Action? restore;
        lock (_restore) _restore.TryGetValue(address, out restore);
        restore?.Invoke();
    }

    public void Clear()
    {
        lock (_restore) _restore.Clear();
    }
}
