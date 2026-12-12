using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Game;

namespace FmEditor.App.ViewModels;

/// <summary>The right-hand editor for one staff member.</summary>
public sealed partial class StaffEditorViewModel : ObservableObject
{
    /// <summary>Tabs as FM shows them (shared with mass edit). "Adaptability" lives in the personality block, Authority and Working With Youngsters in the tendency bytes.</summary>
    private static readonly (string Title, string[] Names)[] Tabs = StaffFieldGroups.Tabs;

    private readonly Staff _staff;
    private readonly Action<string> _status;
    private readonly OriginalStore _originals;

    public string FullName { get; }
    public string Details { get; }
    public IReadOnlyList<FieldCategoryViewModel> Categories { get; }
    public ContractViewModel? Contract { get; }
    public IReadOnlyList<NumberFieldViewModel> Numbers { get; }

    public StaffEditorViewModel(StaffSummary summary, OriginalStore originals, Action<string> status)
    {
        _staff = summary.Staff;
        _status = status;

        _originals = originals;
        originals.Remember(_staff);

        FullName = summary.Name;
        Contract = ContractViewModel.TryCreate(_staff.Contract, status);
        Numbers = _staff.Numbers.Select(n => new NumberFieldViewModel(n, status, "0-10000; which of current and home is which is unverified")).ToList();
        Details = string.Join("  ·  ", new[]
        {
            summary.Nation,
            summary.DateOfBirth is { } dob ? $"born {dob:d MMM yyyy}" : null,
            $"ID {summary.PersonId}",
        }.Where(s => !string.IsNullOrEmpty(s)));

        var categories = Tabs
            .Select(t => new FieldCategoryViewModel(t.Title, t.Names.Select(n => new FieldViewModel(_staff.GroupFor(n), n, status)).ToList()))
            .ToList();
        categories.Add(new("Personality", _staff.Personality.Names.Select(n => new FieldViewModel(_staff.Personality, n, status, PersonalityPresets.Descriptions.GetValueOrDefault(n))).ToList()));
        categories.Add(new("Unmapped", _staff.Attributes.Names.Where(n => n.StartsWith("Unknown"))
            .Select(n => new FieldViewModel(_staff.Attributes, n, status))
            .Concat(_staff.Tendencies.Names.Where(n => n.StartsWith("Tendency")).Select(n => new FieldViewModel(_staff.Tendencies, n, status)))
            .ToList()));
        Categories = categories;
    }

    public IReadOnlyList<string> PersonalityPresetNames { get; } = PersonalityPresets.All.Select(p => p.Name).ToList();

    [RelayCommand]
    private void ApplyPersonality(string? name)
    {
        if (PersonalityPresets.Find(name) is not { } preset) return;
        try
        {
            PersonalityPresets.Apply(_staff.Personality, preset);
            Refresh();
            _status($"{FullName}: personality set to \"{preset.Name}\".");
        }
        catch (Exception ex)
        {
            _status($"Failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private void Refresh()
    {
        foreach (var f in Categories.SelectMany(c => c.Fields)) f.Refresh();
        Contract?.Refresh();
        foreach (var n in Numbers) n.Refresh();
    }

    [RelayCommand]
    private void Revert()
    {
        try
        {
            _originals.Revert(_staff.Address);
            Refresh();
            _status($"Reverted {FullName} to how they were when first opened.");
        }
        catch (Exception ex)
        {
            _status($"Revert failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private void MaxAttributes() => SetNamed(20, $"{FullName}: all staff attributes set to 20.");

    [RelayCommand]
    private void MinAttributes() => SetNamed(1, $"{FullName}: all staff attributes set to 1.");

    /// <summary>Sets every attribute that has a name (not the unmapped bytes, not personality).</summary>
    private void SetNamed(int value, string done)
    {
        try
        {
            foreach (var name in Tabs.SelectMany(t => t.Names).Where(n => n != "Adaptability"))
                _staff.GroupFor(name).Set(name, value);
            Refresh();
            _status(done);
        }
        catch (Exception ex)
        {
            _status($"Failed: {ex.Message}");
        }
    }
}
