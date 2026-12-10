using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Game;
using FmEditor.Memory;

namespace FmEditor.App.ViewModels;

/// <summary>The star in a list row. A separate object so a row can change without being replaced.</summary>
public sealed partial class ShortlistMark : ObservableObject
{
    [ObservableProperty] private string _star = "";
    public bool IsSet => Star.Length > 0;
    public void Set(bool on) => Star = on ? "★" : "";
}

/// <summary>What the editor remembers, the shortlist, "my club", change history, comparing and auto-attach.</summary>
public sealed partial class MainViewModel
{
    private const string ClubCurrency = "Club's own";
    public const string NoClub = "(none)";

    private readonly string _settingsFolder = UserSettings.DefaultFolder;
    public UserSettings Settings { get; }

    public MainViewModel()
    {
        Settings = UserSettings.Load(_settingsFolder);
        RestoreSettings();
        RestoreAttributeFilters();
    }

    // ---- Remembering the setup -------------------------------------------------------------------

#pragma warning disable MVVMTK0034 // setting the fields directly is the point here
    private void RestoreSettings()
    {
        // Backing fields on purpose: nothing is loaded yet, so there is nothing to re-filter or save.
        string Get(string key, string fallback = "") => Settings.Filters.GetValueOrDefault(key, fallback);
        _searchText = Get("search");
        _position = Get("position", AnyPosition);
        PositionOptions = _position == AnyPosition ? [AnyPosition] : [AnyPosition, _position];
        _minAge = Get("minAge");
        _maxAge = Get("maxAge");
        _minCa = Get("minCa");
        _minPa = Get("minPa");
        _expiresBy = Get("expiresBy");
        _selectedRole = RoleOptions.Contains(Get("role")) ? Get("role") : BestRoleOption;
        _minRole = Get("minRole");
        _requireFit = Get("requireFit", "true") == "true";
        _onlyMyClub = Get("onlyMyClub") == "true";
        _shortlistOnly = Get("shortlistOnly") == "true";
        _autoAttach = Settings.AutoAttach;
        _clubNames = Settings.MyClub.Length > 0 ? [NoClub, Settings.MyClub] : [NoClub];
        _selectedMyClub = Settings.MyClub.Length > 0 ? Settings.MyClub : NoClub;
        if (Enum.TryParse(Settings.Mode, out ViewMode mode)) _mode = mode;
    }
#pragma warning restore MVVMTK0034

    public void SaveSettings()
    {
        Settings.Mode = Mode.ToString();
        Settings.AutoAttach = AutoAttach;
        Settings.Filters = new()
        {
            ["search"] = SearchText, ["position"] = Position ?? AnyPosition, ["minAge"] = MinAge, ["maxAge"] = MaxAge,
            ["minCa"] = MinCa, ["minPa"] = MinPa, ["expiresBy"] = ExpiresBy, ["role"] = SelectedRole ?? BestRoleOption,
            ["minRole"] = MinRole, ["requireFit"] = RequireFit ? "true" : "false",
            ["onlyMyClub"] = OnlyMyClub ? "true" : "false", ["shortlistOnly"] = ShortlistOnly ? "true" : "false",
        };
        try
        {
            Settings.Save(_settingsFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Could not save your settings: {ex.Message}";
        }
    }

    // ---- Currency --------------------------------------------------------------------------------

    private Dictionary<string, CurrencyInfo> _currencies = [];

    [ObservableProperty] private IReadOnlyList<string> _currencyOptions = [ClubCurrency];
    [ObservableProperty] private string? _selectedCurrency = ClubCurrency;

    private void LoadCurrencies(IReadOnlyList<CurrencyInfo> currencies)
    {
        _currencies = currencies.ToDictionary(c => $"{c.Name} ({c.Symbol})");
        string chosen = Settings.Currency is { } saved && _currencies.ContainsKey(saved) ? saved : ClubCurrency;
        CurrencyInfo.Preferred = _currencies.GetValueOrDefault(chosen);
        CurrencyOptions = [ClubCurrency, .. _currencies.Keys];
        SelectedCurrency = chosen;
    }

    partial void OnSelectedCurrencyChanged(string? value)
    {
        // The ComboBox reports null while its list is being replaced.
        if (value is null) return;
        var currency = _currencies.GetValueOrDefault(value);
        if (currency == CurrencyInfo.Preferred) return;
        CurrencyInfo.Preferred = currency;
        Settings.Currency = value;
        SaveSettings();

        ApplyFilter();
        OnModeChanged(Mode); // reopen the editor so it shows the new currency
    }

    // ---- My club ---------------------------------------------------------------------------------

    [ObservableProperty] private IReadOnlyList<string> _clubNames = [NoClub];
    [ObservableProperty] private string? _selectedMyClub = NoClub;
    [ObservableProperty] private bool _onlyMyClub;

    private void LoadClubNames()
    {
        var names = _allPlayers.Select(r => r.Club).Append(Settings.MyClub)
            .Where(n => n.Length > 0).Distinct().Order(StringComparer.CurrentCultureIgnoreCase);
        ClubNames = [NoClub, .. names];
        SelectedMyClub = Settings.MyClub.Length > 0 ? Settings.MyClub : NoClub;
    }

    partial void OnSelectedMyClubChanged(string? value)
    {
        if (value is null) return;
        string club = value == NoClub ? "" : value;
        if (club == Settings.MyClub) return;
        Settings.MyClub = club;
        SaveSettings();
        ApplyFilter();
    }

    partial void OnOnlyMyClubChanged(bool value)
    {
        if (value && Settings.MyClub.Length == 0) Status = "Pick your club in the \"My club\" box first.";
        ApplyFilter();
    }

    [RelayCommand]
    private void SetAsMyClub()
    {
        string? club = IsStaffMode ? SelectedStaff?.Club : SelectedPlayer?.Club;
        if (club is not { Length: > 0 }) { Status = "This person has no club."; return; }
        SelectedMyClub = club;
        Status = $"{club} is now your club.";
    }

    // ---- Shortlist -------------------------------------------------------------------------------

    [ObservableProperty] private bool _shortlistOnly;
    partial void OnShortlistOnlyChanged(bool value) => ApplyFilter();

    public string ShortlistLabel =>
        (IsStaffMode ? SelectedStaff?.Mark.IsSet : SelectedPlayer?.Mark.IsSet) == true ? "★ Shortlisted" : "☆ Shortlist";

    private void MarkShortlisted()
    {
        foreach (var r in _allPlayers) r.Mark.Set(Settings.PlayerShortlist.Contains(UserSettings.Key(r.PersonId, r.Name)));
        foreach (var r in _allStaff) r.Mark.Set(Settings.StaffShortlist.Contains(UserSettings.Key(r.PersonId, r.Name)));
    }

    [RelayCommand]
    private void ToggleShortlist()
    {
        // All the highlighted rows follow the current one: on if it is off, off if it is on.
        var (list, rows) = IsStaffMode && SelectedStaff is { } s
            ? (Settings.StaffShortlist, (_selectedStaffRows.Count > 1 ? _selectedStaffRows : [s])
                .Select(r => (r.Mark, Key: UserSettings.Key(r.PersonId, r.Name))).ToList())
            : IsPlayersMode && SelectedPlayer is { } p
                ? (Settings.PlayerShortlist, (_selectedPlayers.Count > 1 ? _selectedPlayers : [p])
                    .Select(r => (r.Mark, Key: UserSettings.Key(r.PersonId, r.Name))).ToList())
                : (null, []);
        if (list is null) return;

        bool on = !(IsStaffMode ? SelectedStaff!.Mark.IsSet : SelectedPlayer!.Mark.IsSet);
        foreach (var (mark, key) in rows)
        {
            if (on) list.Add(key);
            else list.Remove(key);
            mark.Set(on);
        }
        SaveSettings();
        OnPropertyChanged(nameof(ShortlistLabel));
        if (ShortlistOnly && !on) ApplyFilter();
    }

    // ---- Comparing two players -------------------------------------------------------------------

    private PlayerRow? _compareWith;

    public string CompareLabel => _compareWith is null ? "Compare with…" : $"Compare with {_compareWith.Name}";
    public bool CanCompare => _compareWith is not null && SelectedPlayer is not null
                              && SelectedPlayer.Summary.Player.Address != _compareWith.Summary.Player.Address;

    [RelayCommand]
    private void PickForCompare()
    {
        _compareWith = SelectedPlayer;
        NotifyCompare();
        if (_compareWith is not null) Status = $"Now select another player and click \"{CompareLabel}\".";
    }

    private void NotifyCompare()
    {
        OnPropertyChanged(nameof(CompareLabel));
        OnPropertyChanged(nameof(CanCompare));
    }

    /// <summary>Reads both players live; null (with a status message) if that isn't possible.</summary>
    public (string Left, string Right, List<CompareRow> Rows)? BuildComparison()
    {
        if (!CanCompare) return null;
        var (a, b) = (_compareWith!, SelectedPlayer!);
        try
        {
            return (a.Name, b.Name, PlayerComparison.Build(FieldValues.For(a.Summary.Player), FieldValues.For(b.Summary.Player)));
        }
        catch (Exception ex)
        {
            Status = $"Could not compare: {ex.Message}";
            return null;
        }
    }

    // ---- Change history --------------------------------------------------------------------------

    public Task<IReadOnlyList<ItemChange>> ReadChangesAsync() => Task.Run(_originals.Changes);

    /// <summary>Puts the given items back and redraws the editor.</summary>
    public void Revert(IEnumerable<ItemChange> changes)
    {
        int done = 0, failed = 0;
        foreach (var change in changes)
        {
            try { _originals.Revert(change.Address); done++; }
            catch (Exception) { failed++; }
        }
        Status = $"Reverted {done:N0} item(s)." + (failed > 0 ? $" {failed:N0} could not be restored." : "");
        OnModeChanged(Mode);
    }

    // ---- Auto-attach -----------------------------------------------------------------------------

    [ObservableProperty] private bool _autoAttach = true;
    partial void OnAutoAttachChanged(bool value) => SaveSettings();

    private bool _watching;
    private bool MassEditRunning => new[] { _massPlayers, _massStaff, _massClubs }.Any(m => m?.IsBusy == true);

    /// <summary>Called every few seconds: attaches when FM is ready, and notices when it closes or loads another save.</summary>
    public async Task WatchGameAsync()
    {
        if (_watching || IsBusy || MassEditRunning) return;
        _watching = true;
        try
        {
            int? running = await Task.Run(() => GameLocator.Find()?.Id);
            if (IsBusy) return;

            if (_session is { } session)
            {
                if (running != session.Process.ProcessId)
                {
                    Detach();
                    Status = "FM27 was closed.";
                }
                else if (SaveChanged())
                {
                    if (AutoAttach) await AttachAsync(quiet: true);
                    else Status = "Another save was loaded. Click Attach to FM27 again.";
                }
            }
            else if (AutoAttach && running is not null)
            {
                await AttachAsync(quiet: true);
            }
        }
        catch (Exception ex)
        {
            Status = $"Could not check on FM27: {ex.Message}";
        }
        finally
        {
            _watching = false;
        }
    }

    /// <summary>True once most of a sample of players are no longer where they were found.</summary>
    private bool SaveChanged()
    {
        if (_allPlayers.Count == 0) return false;
        int step = Math.Max(1, _allPlayers.Count / 40);
        var sample = _allPlayers.Where((_, i) => i % step == 0).ToList();
        return sample.Count(r => !r.Summary.Player.IsCurrent) > sample.Count / 2;
    }
}
