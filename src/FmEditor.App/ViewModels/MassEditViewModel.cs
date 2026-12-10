using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Game;

namespace FmEditor.App.ViewModels;

/// <summary>
/// The "Mass edit" panel: pick a field, an operation and a value, and apply it to every item in the list as it is
/// currently filtered. Applying takes two clicks (the first shows exactly how many will change) and can be undone.
/// </summary>
public sealed partial class MassEditViewModel : ObservableObject
{
    private static readonly (string Label, MassOp Op)[] Operations =
    [
        ("Add", MassOp.Add),
        ("Subtract", MassOp.Subtract),
        ("Set to", MassOp.Set),
        ("Multiply by %", MassOp.Multiply),
        ("Raise to at least", MassOp.AtLeast),
        ("Cap at most", MassOp.AtMost),
    ];

    private readonly IMassEditor _editor;
    private readonly Action<string> _status;
    private readonly Func<Task> _afterChange;
    private readonly Func<string>? _scope;
    private bool _armed;

    public string Title => $"Mass edit: {_scope?.Invoke() ?? $"every one of the {_editor.Noun} in the list"}";
    public IReadOnlyList<string> FieldNames { get; }
    public IReadOnlyList<string> OperationNames { get; } = Operations.Select(o => o.Label).ToList();

    [ObservableProperty] private string _selectedField;
    [ObservableProperty] private string _selectedOperation = "Add";
    [ObservableProperty] private string _valueText = "1";
    [ObservableProperty] private string _preview = "";
    [ObservableProperty] private string _applyLabel = "Apply";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _canUndo;

    public MassEditViewModel(IMassEditor editor, Action<string> status, Func<Task> afterChange, Func<string>? scope = null)
    {
        _editor = editor;
        _status = status;
        _scope = scope;
        _afterChange = afterChange;
        FieldNames = editor.FieldNames;
        _selectedField = FieldNames[0];
        Refresh();
    }

    /// <summary>Call when the list changes (filters, reload) so the preview and the confirmation stay accurate.</summary>
    public void Refresh()
    {
        Disarm();
        OnPropertyChanged(nameof(Title));
        CanUndo = _editor.CanUndo;
        Preview = TryGetRequest(out int field, out var op, out long value, out string? error)
            ? _editor.Preview(field, op, value)
            : error!;
    }

    partial void OnSelectedFieldChanged(string value) => Refresh();
    partial void OnSelectedOperationChanged(string value) => Refresh();
    partial void OnValueTextChanged(string value) => Refresh();

    private void Disarm()
    {
        _armed = false;
        ApplyLabel = "Apply";
    }

    private bool TryGetRequest(out int field, out MassOp op, out long value, out string? error)
    {
        field = FieldNames.ToList().IndexOf(SelectedField);
        op = Operations.FirstOrDefault(o => o.Label == SelectedOperation).Op;
        value = 0;
        error = null;
        if (field < 0) { error = "Choose what to change."; return false; }
        if (!ClubEditorViewModel.TryParseMoney(ValueText, out value))
        {
            error = $"\"{ValueText}\" isn't a number. Try 1, 150, 1500000 or 1.5m.";
            return false;
        }
        return true;
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (IsBusy) return;
        if (!TryGetRequest(out int field, out var op, out long value, out string? error)) { Preview = error!; return; }

        int count = _editor.TargetCount;
        if (count == 0) { _status($"There are no {_editor.Noun} in the list to change."); return; }

        // First click arms; second click applies. Anything that changes the request disarms.
        if (!_armed)
        {
            _armed = true;
            ApplyLabel = $"Click again to change {count:N0} {_editor.Noun}";
            return;
        }

        Disarm();
        IsBusy = true;
        try
        {
            _status($"Applying to {count:N0} {_editor.Noun}...");
            var result = await Task.Run(() => _editor.Apply(field, op, value));
            _status($"Mass edit done: changed {result.Changed:N0} of {result.Targets:N0} {_editor.Noun}" +
                    (result.Failed > 0 ? $" ({result.Failed:N0} failed: {result.FirstError})" : "") + ". Undo is available.");
            await _afterChange();
        }
        catch (Exception ex)
        {
            _status($"Mass edit failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
            Refresh();
        }
    }

    [RelayCommand]
    private async Task UndoAsync()
    {
        if (IsBusy || !_editor.CanUndo) return;
        IsBusy = true;
        try
        {
            var result = await Task.Run(() => _editor.Undo());
            _status($"Undone: put back {result.Changed:N0} {_editor.Noun}" + (result.Failed > 0 ? $" ({result.Failed:N0} failed: {result.FirstError})" : "") + ".");
            await _afterChange();
        }
        catch (Exception ex)
        {
            _status($"Undo failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
            Refresh();
        }
    }
}
