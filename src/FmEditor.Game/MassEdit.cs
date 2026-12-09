namespace FmEditor.Game;

/// <summary>What a mass edit does to each value it touches.</summary>
public enum MassOp { Set, Add, Subtract, Multiply, AtLeast, AtMost }

/// <summary>One live number that can be read and written (an attribute, a wage, a balance...).</summary>
public readonly record struct ValueSlot(Func<long> Get, Action<long> Set);

/// <summary>A thing that can be mass-edited: a display name and, for each target, the numbers it covers.</summary>
public sealed record MassField<T>(string Name, Func<T, IEnumerable<ValueSlot>> Slots);

public readonly record struct MassResult(int Targets, int Changed, int Failed, string? FirstError);

public static class MassMath
{
    /// <summary>The new value. <see cref="MassOp.Multiply"/> takes a percentage (110 = +10%).</summary>
    public static long Compute(MassOp op, long current, long value) => op switch
    {
        MassOp.Set => value,
        MassOp.Add => current + value,
        MassOp.Subtract => current - value,
        MassOp.Multiply => (long)Math.Round(current * (double)value / 100.0),
        MassOp.AtLeast => Math.Max(current, value),
        MassOp.AtMost => Math.Min(current, value),
        _ => current,
    };

    public static string Describe(MassOp op, long value) => op switch
    {
        MassOp.Set => $"Set to {value:N0}",
        MassOp.Add => $"Add {value:N0} to",
        MassOp.Subtract => $"Subtract {value:N0} from",
        MassOp.Multiply => $"Multiply by {value:N0}%",
        MassOp.AtLeast => $"Raise to at least {value:N0}:",
        MassOp.AtMost => $"Cap at most {value:N0}:",
        _ => "Change",
    };
}

/// <summary>Type-erased view of a <see cref="MassEditor{T}"/> so one UI panel can drive players, staff and clubs.</summary>
public interface IMassEditor
{
    /// <summary>"players", "staff" or "clubs".</summary>
    string Noun { get; }
    IReadOnlyList<string> FieldNames { get; }
    int TargetCount { get; }
    bool CanUndo { get; }

    /// <summary>Plain-English summary of what Apply would do, with a before → after example from the first target.</summary>
    string Preview(int fieldIndex, MassOp op, long value);

    MassResult Apply(int fieldIndex, MassOp op, long value);

    /// <summary>Puts every target of the last Apply back exactly as it was.</summary>
    MassResult Undo();
}

/// <summary>
/// Applies one operation to one field of every target in a list, remembering how to undo it.
/// Targets are supplied lazily so the editor always acts on the list as the user currently sees it.
/// </summary>
public sealed class MassEditor<T> : IMassEditor
{
    private readonly IReadOnlyList<MassField<T>> _fields;
    private readonly Func<IReadOnlyList<T>> _targets;
    private readonly Func<T, Action> _snapshot;
    private readonly Action<T>? _beforeEdit;
    private readonly Func<T, string> _name;
    private List<Action> _undo = [];

    public string Noun { get; }

    /// <param name="snapshot">Captures everything an edit could change and returns the action that puts it back.</param>
    /// <param name="beforeEdit">Runs once per target before it is touched (e.g. remember the original for per-item Revert).</param>
    public MassEditor(string noun, IReadOnlyList<MassField<T>> fields, Func<IReadOnlyList<T>> targets,
        Func<T, Action> snapshot, Func<T, string> name, Action<T>? beforeEdit = null)
    {
        Noun = noun;
        _fields = fields;
        _targets = targets;
        _snapshot = snapshot;
        _name = name;
        _beforeEdit = beforeEdit;
    }

    public IReadOnlyList<string> FieldNames => _fields.Select(f => f.Name).ToList();
    public int TargetCount => _targets().Count;
    public bool CanUndo => _undo.Count > 0;

    public string Preview(int fieldIndex, MassOp op, long value)
    {
        var targets = _targets();
        if (targets.Count == 0) return $"Nothing to change: there are no {Noun} in the list.";
        var field = _fields[fieldIndex];
        string text = $"{MassMath.Describe(op, value)} {field.Name} for {targets.Count:N0} {Noun}.";

        // Show a real before → after from the first target that has this field.
        foreach (var target in targets.Take(50))
        {
            var slot = field.Slots(target).Cast<ValueSlot?>().FirstOrDefault();
            if (slot is not { } s) continue;
            long before = s.Get();
            return $"{text}  Example, {_name(target)}: {before:N0} → {MassMath.Compute(op, before, value):N0}.";
        }
        return $"{text}  (None of the first {Math.Min(50, targets.Count)} {Noun} have this value, so nothing may change.)";
    }

    public MassResult Apply(int fieldIndex, MassOp op, long value)
    {
        var targets = _targets().ToList();
        var field = _fields[fieldIndex];
        var undo = new List<Action>(targets.Count);
        int changed = 0, failed = 0;
        string? firstError = null;

        foreach (var target in targets)
        {
            try
            {
                _beforeEdit?.Invoke(target);
                var restore = _snapshot(target);
                bool any = false;
                foreach (var slot in field.Slots(target))
                {
                    long before = slot.Get();
                    long after = MassMath.Compute(op, before, value);
                    if (after == before) continue;
                    slot.Set(after);
                    if (slot.Get() != before) any = true; // the game may have clamped it back
                }
                undo.Add(restore);
                if (any) changed++;
            }
            catch (Exception ex)
            {
                failed++;
                firstError ??= ex.Message;
            }
        }

        _undo = undo;
        return new MassResult(targets.Count, changed, failed, firstError);
    }

    public MassResult Undo()
    {
        int restored = 0, failed = 0;
        string? firstError = null;
        for (int i = _undo.Count - 1; i >= 0; i--)
        {
            try { _undo[i](); restored++; }
            catch (Exception ex) { failed++; firstError ??= ex.Message; }
        }
        _undo = [];
        return new MassResult(restored + failed, restored, failed, firstError);
    }
}
