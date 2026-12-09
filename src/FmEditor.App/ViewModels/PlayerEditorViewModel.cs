using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Game;

namespace FmEditor.App.ViewModels;

/// <summary>The right-hand editor for one player.</summary>
public sealed partial class PlayerEditorViewModel : ObservableObject
{
    // How the attributes are grouped on screen (shared with mass edit). Names must match layouts/*.json.
    public static readonly (string Title, string[] Names)[] AttributeTabs = PlayerFieldGroups.AttributeTabs;

    private static readonly string[] VisibleAttributeTabs = ["Technical", "Mental", "Physical"];

    private readonly Player _player;
    private readonly OriginalValues _originals;
    private readonly Action<string> _status;

    public string FullName { get; }
    public string Details { get; }
    public IReadOnlyList<NumberFieldViewModel> Numbers { get; }
    public ContractViewModel? Contract { get; }
    public IReadOnlyList<FieldCategoryViewModel> Categories { get; }

    private readonly IReadOnlyList<CompiledRole>? _roles;

    /// <summary>The roles this player suits best (position 12+), as an estimate from their live attributes.</summary>
    [ObservableProperty] private string _rolesText = "";

    public PlayerEditorViewModel(PlayerSummary summary, OriginalValues originals, Action<string> status, IReadOnlyList<CompiledRole>? roles = null)
    {
        _player = summary.Player;
        _originals = originals;
        _roles = roles;
        _status = status;

        // Remember the untouched bytes the first time this player is opened, so Revert is exact.
        originals.Capture(_player);

        FullName = summary.Name;
        var parts = new[]
        {
            summary.Club.Length > 0 ? summary.Club : "No club",
            summary.Nation,
            summary.DateOfBirth is { } dob ? $"born {dob:d MMM yyyy}" : null,
            summary.BestPositions.Length > 0 ? summary.BestPositions : null,
            $"ID {summary.PersonId}",
        };
        Details = string.Join("  ·  ", parts.Where(p => !string.IsNullOrEmpty(p)));

        Contract = ContractViewModel.TryCreate(_player.Contract, status);
        UpdateRoles();

        Numbers =
        [
            new(_player.CurrentAbility, status),
            new(_player.PotentialAbility, status),
            new(_player.CurrentReputation, status, "unverified label"),
            new(_player.HomeReputation, status, "unverified label"),
            new(_player.WorldReputation, status),
            new(_player.Height, status),
        ];

        var categories = AttributeTabs
            .Select(t => new FieldCategoryViewModel(t.Title, t.Names.Select(n => Field(_player.Attributes, n)).ToList()))
            .ToList();
        categories.Add(new FieldCategoryViewModel("Positions", _player.Positions.Names.Select(n => Field(_player.Positions, n)).ToList()));
        categories.Add(new FieldCategoryViewModel("Personality", _player.Personality.Names.Select(n => new FieldViewModel(_player.Personality, n, status, PersonalityPresets.Descriptions.GetValueOrDefault(n))).ToList()));
        Categories = categories;
    }

    private FieldViewModel Field(FieldGroup group, string name) => new(group, name, _status);

    /// <summary>Re-scores every role from the player's live attributes and lists the best six they can play.</summary>
    private void UpdateRoles()
    {
        if (_roles is null) { RolesText = ""; return; }
        try
        {
            var attributes = _player.Attributes.ReadAll();
            var positions = _player.Positions.ReadAll();
            var best = _roles
                .Where(r => r.Fit(positions) >= RoleCatalog.MinimumFit)
                .Select(r => (r.Name, Score: r.Rate(attributes)))
                .OrderByDescending(x => x.Score)
                .Take(6)
                .Select(x => $"{x.Name} {x.Score:N0}%");
            string text = string.Join("  ·  ", best);
            RolesText = text.Length > 0 ? text : "No position rated 12+ for any role.";
        }
        catch (Exception)
        {
            RolesText = "";
        }
    }

    private IEnumerable<FieldViewModel> Tab(string title) => Categories.First(c => c.Title == title).Fields;

    [RelayCommand]
    private void Refresh()
    {
        foreach (var n in Numbers) n.Refresh();
        Contract?.Refresh();
        UpdateRoles();
        foreach (var field in Categories.SelectMany(c => c.Fields)) field.Refresh();
    }

    [RelayCommand]
    private void Revert()
    {
        Try(() => { _originals.Restore(_player); Contract?.Revert(); }, $"Reverted {FullName} to how they were when first opened.");
    }


    // ---- Personality presets -------------------------------------------------------------------

    public IReadOnlyList<string> PersonalityPresetNames { get; } = PersonalityPresets.All.Select(p => p.Name).ToList();

    [RelayCommand]
    private void ApplyPersonality(string? name)
    {
        if (PersonalityPresets.Find(name) is not { } preset) return;
        Try(() => PersonalityPresets.Apply(_player.Personality, preset), $"{FullName}: personality set to \"{preset.Name}\".");
    }

    // ---- Quick actions -------------------------------------------------------------------------

    [RelayCommand]
    private void AttributesUp() => Try(() => AdjustVisible(+1), $"{FullName}: all technical, mental and physical attributes +1.");

    [RelayCommand]
    private void AttributesDown() => Try(() => AdjustVisible(-1), $"{FullName}: all technical, mental and physical attributes −1.");

    [RelayCommand]
    private void MaxPotential() => Try(() => _player.PotentialAbility.Set(200), $"{FullName}: potential ability set to 200.");

    [RelayCommand]
    private void MatchCaToPa() => Try(() => _player.CurrentAbility.Set(_player.PotentialAbility.Get()),
        $"{FullName}: current ability raised to match potential.");

    [RelayCommand]
    private void PerfectHidden() => Try(() =>
    {
        _player.Attributes.Set("Consistency", 20);
        _player.Attributes.Set("ImportantMatches", 20);
        _player.Attributes.Set("Versatility", 20);
        _player.Attributes.Set("InjuryProneness", 1);
        _player.Attributes.Set("Dirtiness", 1);
    }, $"{FullName}: hidden attributes set to ideal (Consistency/Important Matches/Versatility 20, Injury Proneness/Dirtiness 1).");

    private void AdjustVisible(int delta)
    {
        foreach (var field in VisibleAttributeTabs.SelectMany(Tab).Where(f => f.Name is not ("LeftFoot" or "RightFoot")))
            _player.Attributes.Set(field.Name, field.Value + delta);
    }

    private void Try(Action action, string done)
    {
        try
        {
            action();
            Refresh();
            _status(done);
        }
        catch (Exception ex)
        {
            _status($"Failed: {ex.Message}");
        }
    }
}

/// <summary>Per-session backup of each player's original bytes, keyed by object address.</summary>
public sealed class OriginalValues
{
    private readonly Dictionary<nint, Saved> _byPlayer = new();

    private sealed record Saved(byte[] Attributes, byte[] Positions, byte[] Personality, int[] Numbers);

    public void Capture(Player player)
    {
        if (_byPlayer.ContainsKey(player.Address)) return;
        _byPlayer[player.Address] = new Saved(
            player.Attributes.ReadAll(), player.Positions.ReadAll(), player.Personality.ReadAll(),
            player.Numbers.Select(n => n.Get()).ToArray());
    }

    public void Restore(Player player)
    {
        if (!_byPlayer.TryGetValue(player.Address, out var saved)) return;
        player.Attributes.WriteAll(saved.Attributes);
        player.Positions.WriteAll(saved.Positions);
        player.Personality.WriteAll(saved.Personality);
        for (int i = 0; i < saved.Numbers.Length; i++) player.Numbers[i].Set(saved.Numbers[i]);
    }

    public int EditedCount => _byPlayer.Count;
}
