using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Game;

namespace FmEditor.App.ViewModels;

/// <summary>The right-hand editor for one staff member.</summary>
public sealed partial class StaffEditorViewModel : ObservableObject
{
    /// <summary>Tabs as FM shows them. "Adaptability" lives in the personality block, the rest in the attribute block.</summary>
    private static readonly (string Title, string[] Names)[] Tabs =
    [
        ("Coaching", ["Attacking", "Defending", "Fitness", "Goalkeeping", "Possession", "SetPieces", "Tactical", "Technical", "WorkingWithYoungsters"]),
        ("Mental", ["Adaptability", "Authority", "Motivating", "PeopleManagement"]),
        ("Knowledge", ["JudgingPlayerAbility", "JudgingPlayerPotential", "JudgingStaffAbility", "Negotiating", "TacticalKnowledge"]),
        ("Scouting", ["AnalysingData"]),
        ("Medical", ["Physiotherapy", "SportsScience"]),
    ];

    private static readonly Dictionary<nint, (byte[] Block, byte[] Personality)> Originals = new();

    private readonly Staff _staff;
    private readonly Action<string> _status;
    private readonly (byte[] Block, byte[] Personality) _original;

    public string FullName { get; }
    public string Details { get; }
    public IReadOnlyList<FieldCategoryViewModel> Categories { get; }
    public ContractViewModel? Contract { get; }

    public StaffEditorViewModel(StaffSummary summary, Action<string> status)
    {
        _staff = summary.Staff;
        _status = status;

        // Attributes.ReadAll covers the whole block (tendencies + attributes), so one snapshot restores both.
        if (!Originals.TryGetValue(_staff.Address, out var saved))
            Originals[_staff.Address] = saved = (_staff.Attributes.ReadAll(), _staff.Personality.ReadAll());
        _original = saved;

        FullName = summary.Name;
        Contract = ContractViewModel.TryCreate(_staff.Contract, status);
        Details = string.Join("  ·  ", new[]
        {
            summary.Nation,
            summary.DateOfBirth is { } dob ? $"born {dob:d MMM yyyy}" : null,
            $"ID {summary.PersonId}",
        }.Where(s => !string.IsNullOrEmpty(s)));

        var categories = Tabs
            .Select(t => new FieldCategoryViewModel(t.Title, t.Names.Select(n => new FieldViewModel(GroupFor(n), n, status)).ToList()))
            .ToList();
        categories.Add(new("Personality", _staff.Personality.Names.Select(n => new FieldViewModel(_staff.Personality, n, status)).ToList()));
        categories.Add(new("Unmapped", _staff.Attributes.Names.Where(n => n.StartsWith("Unknown"))
            .Select(n => new FieldViewModel(_staff.Attributes, n, status))
            .Concat(_staff.Tendencies.Names.Where(n => n.StartsWith("Tendency")).Select(n => new FieldViewModel(_staff.Tendencies, n, status)))
            .ToList()));
        Categories = categories;
    }

    /// <summary>Which stored block an attribute lives in: personality (Adaptability), tendency bytes (Authority, Working With Youngsters) or the attribute block.</summary>
    private FieldGroup GroupFor(string name) =>
        _staff.Personality.Layout.Fields.ContainsKey(name) ? _staff.Personality
        : _staff.Tendencies.Layout.Fields.ContainsKey(name) ? _staff.Tendencies
        : _staff.Attributes;

    [RelayCommand]
    private void Refresh()
    {
        foreach (var f in Categories.SelectMany(c => c.Fields)) f.Refresh();
        Contract?.Refresh();
    }

    [RelayCommand]
    private void Revert()
    {
        try
        {
            _staff.Attributes.WriteAll(_original.Block);
            _staff.Personality.WriteAll(_original.Personality);
            Contract?.Revert();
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
                GroupFor(name).Set(name, value);
            Refresh();
            _status(done);
        }
        catch (Exception ex)
        {
            _status($"Failed: {ex.Message}");
        }
    }
}
