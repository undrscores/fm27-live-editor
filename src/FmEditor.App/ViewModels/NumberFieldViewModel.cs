using CommunityToolkit.Mvvm.ComponentModel;
using FmEditor.Game;

namespace FmEditor.App.ViewModels;

/// <summary>An editable 16-bit number (CA, PA, reputation). Setting Value writes to the game immediately.</summary>
public sealed partial class NumberFieldViewModel : ObservableObject
{
    private readonly NumberField _field;
    private readonly Action<string> _reportError;
    private bool _refreshing;

    public string DisplayName => _field.Name;
    public int Min => _field.Min;
    public int Max => _field.Max;
    public string? Note { get; }

    [ObservableProperty] private int _value;

    public NumberFieldViewModel(NumberField field, Action<string> reportError, string? note = null)
    {
        _field = field;
        _reportError = reportError;
        Note = note;
        Refresh();
    }

    public void Refresh()
    {
        _refreshing = true;
        try { Value = _field.Get(); }
        catch (Exception ex) { _reportError($"Could not read {DisplayName}: {ex.Message}"); }
        finally { _refreshing = false; }
    }

    partial void OnValueChanged(int value)
    {
        if (_refreshing) return;
        try
        {
            _field.Set(value);
            int stored = _field.Get();
            if (stored != value) { _refreshing = true; Value = stored; _refreshing = false; } // show the clamped value
        }
        catch (Exception ex)
        {
            _reportError($"Could not write {DisplayName}: {ex.Message}");
        }
    }
}
