using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using FmEditor.Game;

namespace FmEditor.App.ViewModels;

/// <summary>One editable value (an attribute, position or personality trait). Setting Value writes to the game immediately.</summary>
public sealed partial class FieldViewModel : ObservableObject
{
    private readonly FieldGroup _group;
    private readonly Action<string> _reportError;
    private bool _refreshing;

    public string Name { get; }
    public string DisplayName { get; }

    [ObservableProperty] private int _value;
    [ObservableProperty] private byte _raw;

    /// <summary>Optional plain-English explanation shown in the tooltip (personality traits use this).</summary>
    public string? Description { get; }

    /// <summary>The hover text: the explanation (if any) and the exact number stored in the game.</summary>
    public string Tooltip => Description is null
        ? $"Stored value in memory: {Raw}"
        : $"{Description}{Environment.NewLine}Stored value in memory: {Raw}";

    partial void OnRawChanged(byte value) => OnPropertyChanged(nameof(Tooltip));

    public FieldViewModel(FieldGroup group, string name, Action<string> reportError, string? description = null)
    {
        _group = group;
        _reportError = reportError;
        Name = name;
        DisplayName = Humanize(name);
        Description = description;
        Refresh();
    }

    public void Refresh()
    {
        _refreshing = true;
        try
        {
            Raw = _group.GetRaw(Name);
            Value = _group.ToDisplay(Raw);
        }
        catch (Exception ex)
        {
            _reportError($"Could not read {DisplayName}: {ex.Message}");
        }
        finally
        {
            _refreshing = false;
        }
    }

    partial void OnValueChanged(int value)
    {
        if (_refreshing) return;
        try
        {
            // Skip the write if the slider only moved within the same displayed value.
            if (_group.ToDisplay(Raw) == value) return;
            _group.Set(Name, value);
            Raw = _group.GetRaw(Name);
        }
        catch (Exception ex)
        {
            _reportError($"Could not write {DisplayName}: {ex.Message}");
        }
    }

    /// <summary>"FreeKickTaking" -> "Free Kick Taking", "AMC" stays "AMC".</summary>
    private static string Humanize(string name) => NameFormat.Humanize(name);
}

/// <summary>A tab in the editor: a titled list of fields.</summary>
public sealed record FieldCategoryViewModel(string Title, IReadOnlyList<FieldViewModel> Fields)
{
    /// <summary>Tab name for screen readers and UI automation (otherwise they see the type name).</summary>
    public override string ToString() => Title;
}
