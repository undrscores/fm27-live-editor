using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Game;

namespace FmEditor.App.ViewModels;

/// <summary>The right-hand editor for one staff member. Attribute names are not mapped yet, so values are numbered.</summary>
public sealed partial class StaffEditorViewModel : ObservableObject
{
    private readonly Staff _staff;
    private readonly Action<string> _status;
    private readonly byte[] _original;
    private static readonly Dictionary<nint, byte[]> Originals = new();

    public string FullName { get; }
    public string Details { get; }
    public IReadOnlyList<FieldCategoryViewModel> Categories { get; }

    public StaffEditorViewModel(StaffSummary summary, Action<string> status)
    {
        _staff = summary.Staff;
        _status = status;

        // Attributes.ReadAll covers the whole block (tendencies + attributes), so one snapshot restores both.
        if (!Originals.TryGetValue(_staff.Address, out var saved))
            Originals[_staff.Address] = saved = _staff.Attributes.ReadAll();
        _original = saved;

        FullName = summary.Name;
        Details = string.Join("  ·  ", new[]
        {
            summary.Nation,
            summary.DateOfBirth is { } dob ? $"born {dob:d MMM yyyy}" : null,
            $"ID {summary.PersonId}",
        }.Where(s => !string.IsNullOrEmpty(s)));

        Categories =
        [
            new("Attributes (unmapped)", _staff.Attributes.Names.Select(n => new FieldViewModel(_staff.Attributes, n, status)).ToList()),
            new("Tendencies (unmapped)", _staff.Tendencies.Names.Select(n => new FieldViewModel(_staff.Tendencies, n, status)).ToList()),
        ];
    }

    [RelayCommand]
    private void Refresh()
    {
        foreach (var f in Categories.SelectMany(c => c.Fields)) f.Refresh();
    }

    [RelayCommand]
    private void Revert()
    {
        try
        {
            _staff.Attributes.WriteAll(_original);
            Refresh();
            _status($"Reverted {FullName} to how they were when first opened.");
        }
        catch (Exception ex)
        {
            _status($"Revert failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private void MaxAttributes()
    {
        try
        {
            foreach (var name in _staff.Attributes.Names) _staff.Attributes.Set(name, 20);
            Refresh();
            _status($"{FullName}: all staff attributes set to 20.");
        }
        catch (Exception ex)
        {
            _status($"Failed: {ex.Message}");
        }
    }
}
