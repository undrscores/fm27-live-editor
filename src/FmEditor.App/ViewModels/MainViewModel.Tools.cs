using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Game;

namespace FmEditor.App.ViewModels;

/// <summary>One line of the attribute filter panel.</summary>
public sealed partial class AttributeFilterRow : ObservableObject
{
    private readonly Action _changed;

    public AttributeFilterRow(string attribute, string minimum, Action changed)
    {
        _attribute = attribute;
        _minimum = minimum;
        _changed = changed;
    }

    [ObservableProperty] private string _attribute;
    [ObservableProperty] private string _minimum;

    partial void OnAttributeChanged(string value) => _changed();
    partial void OnMinimumChanged(string value) => _changed();
}

/// <summary>Several rows at once, attribute filters, copying attributes, the squad overview, undo and folding panels.</summary>
public sealed partial class MainViewModel
{
    // ---- Several rows at once --------------------------------------------------------------------

    private IReadOnlyList<PlayerRow> _selectedPlayers = [];
    private IReadOnlyList<StaffRow> _selectedStaffRows = [];

    public IReadOnlyList<PlayerRow> SelectedPlayers => _selectedPlayers;

    public void SetSelection(IReadOnlyList<PlayerRow> rows)
    {
        _selectedPlayers = rows;
        _massPlayers?.Refresh();
    }

    public void SetSelection(IReadOnlyList<StaffRow> rows)
    {
        _selectedStaffRows = rows;
        _massStaff?.Refresh();
    }

    // Two or more highlighted rows narrow a mass edit to just those; otherwise it covers the filtered list.
    private IReadOnlyList<PlayerRow> TargetPlayers => _selectedPlayers.Count > 1 ? _selectedPlayers : Players;
    private IReadOnlyList<StaffRow> TargetStaff => _selectedStaffRows.Count > 1 ? _selectedStaffRows : Staff;
    private string PlayerScope => _selectedPlayers.Count > 1 ? $"the {_selectedPlayers.Count:N0} selected players" : "every one of the players in the list";
    private string StaffScope => _selectedStaffRows.Count > 1 ? $"the {_selectedStaffRows.Count:N0} selected staff" : "every one of the staff in the list";

    // ---- Attribute filters -----------------------------------------------------------------------

    private static readonly Dictionary<string, string> AttributeByLabel =
        PlayerFieldGroups.AttributeTabs.SelectMany(t => t.Names).ToDictionary(NameFormat.Humanize);

    public IReadOnlyList<string> AttributeLabels { get; } = AttributeByLabel.Keys.Order().ToList();
    public ObservableCollection<AttributeFilterRow> AttributeFilterRows { get; } = [];
    [ObservableProperty] private bool _showAttributeFilters;

    public string AttributeButtonLabel => ActiveAttributeFilters().Count is var n && n > 0 ? $"Attributes ({n})…" : "Attributes…";

#pragma warning disable MVVMTK0034 // restoring before the view is bound
    private void RestoreAttributeFilters()
    {
        foreach (var filter in Settings.AttributeFilters.Select(AttributeFilter.Parse).OfType<AttributeFilter>())
            AttributeFilterRows.Add(new(NameFormat.Humanize(filter.Attribute), filter.Minimum.ToString(), AttributeFiltersChanged));
        _showAttributeFilters = AttributeFilterRows.Count > 0;
    }
#pragma warning restore MVVMTK0034

    private List<AttributeFilter> ActiveAttributeFilters() => AttributeFilterRows
        .Where(r => AttributeByLabel.ContainsKey(r.Attribute ?? "") && int.TryParse(r.Minimum, out _))
        .Select(r => new AttributeFilter(AttributeByLabel[r.Attribute], int.Parse(r.Minimum)))
        .ToList();

    private void AttributeFiltersChanged()
    {
        Settings.AttributeFilters = ActiveAttributeFilters().Select(f => f.ToString()).ToList();
        OnPropertyChanged(nameof(AttributeButtonLabel));
        ApplyFilter();
    }

    [RelayCommand]
    private void ToggleAttributeFilters()
    {
        ShowAttributeFilters = !ShowAttributeFilters;
        if (ShowAttributeFilters && AttributeFilterRows.Count == 0) AddAttributeFilter();
    }

    [RelayCommand]
    private void AddAttributeFilter() => AttributeFilterRows.Add(new("Pace", "15", AttributeFiltersChanged));

    [RelayCommand]
    private void RemoveAttributeFilter(AttributeFilterRow row)
    {
        AttributeFilterRows.Remove(row);
        AttributeFiltersChanged();
    }

    private void ClearAttributeFilters()
    {
        AttributeFilterRows.Clear();
        ShowAttributeFilters = false;
        AttributeFiltersChanged();
    }

    // ---- Copying one player onto others ----------------------------------------------------------

    private PlayerClipboard? _clipboard;
    public string? CopiedFrom => _clipboard?.Name;

    public void CopyPlayer()
    {
        if (SelectedPlayer is not { } row) return;
        try
        {
            _clipboard = PlayerClipboard.Copy(row.Summary.Player);
            Status = $"Copied {row.Name}. Right-click other players to paste.";
        }
        catch (Exception ex)
        {
            Status = $"Could not copy {row.Name}: {ex.Message}";
        }
    }

    public void PasteOntoSelection(CopyParts parts)
    {
        if (_clipboard is not { } copy) return;
        var targets = _selectedPlayers.Count > 0 ? _selectedPlayers : SelectedPlayer is { } one ? [one] : [];
        int done = 0, failed = 0;
        foreach (var row in targets)
        {
            try
            {
                _originals.Remember(row.Summary.Player);
                copy.Paste(row.Summary.Player, parts);
                done++;
            }
            catch (Exception) { failed++; }
        }
        Status = $"Pasted {copy.Name}'s {(parts == CopyParts.All ? "attributes, positions and personality" : parts.ToString().ToLowerInvariant())} onto {done:N0} player(s)."
                 + (failed > 0 ? $" {failed:N0} failed." : "");
        OnModeChanged(Mode);
    }

    // ---- Squad overview --------------------------------------------------------------------------

    /// <summary>Null (with a status message) until a club is chosen and its players are loaded.</summary>
    public (string Title, SquadReport Report, string Symbol, double Rate)? BuildSquad()
    {
        string club = Settings.MyClub;
        if (club.Length == 0) { Status = "Pick your club in the \"My club\" box first."; return null; }
        var squad = _allPlayers.Where(r => r.Club == club)
            .Select(r => new SquadPlayer(r.Name, r.Age, r.CA, r.Summary.WageBase, r.Summary.ContractExpiry, r.Summary.Positions))
            .ToList();
        if (squad.Count == 0 || _layout is null) { Status = $"No players loaded for {club}."; return null; }

        var positions = _layout.Positions.Fields.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToList();
        var currency = CurrencyInfo.Preferred ?? CurrencyInfo.Base;
        return (club, SquadReport.Build(squad, _gameDate, positions), currency.Symbol, currency.Rate);
    }

    // ---- Undo and refresh ------------------------------------------------------------------------

    public void UndoLastEdit()
    {
        if (_session is null) return;
        try
        {
            var (restored, failed) = _session.Journal.Undo();
            Status = restored + failed == 0 ? "Nothing to undo."
                : $"Undid the last edit ({restored:N0} value(s))." + (failed > 0 ? $" {failed:N0} could not be restored." : "");
            OnModeChanged(Mode);
        }
        catch (Exception ex)
        {
            Status = $"Could not undo: {ex.Message}";
        }
    }

    public void RefreshEditor() => OnModeChanged(Mode);

    // ---- Folding panels --------------------------------------------------------------------------

    public bool NumbersOpen { get => IsOpen("numbers"); set => SetOpen("numbers", value); }
    public bool ContractOpen { get => IsOpen("contract"); set => SetOpen("contract", value); }
    public bool PersonalityOpen { get => IsOpen("personality"); set => SetOpen("personality", value); }

    private bool IsOpen(string panel) => !Settings.CollapsedPanels.Contains(panel);

    private void SetOpen(string panel, bool open)
    {
        if (open) Settings.CollapsedPanels.Remove(panel);
        else Settings.CollapsedPanels.Add(panel);
    }
}
