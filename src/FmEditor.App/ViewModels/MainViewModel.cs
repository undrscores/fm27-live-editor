using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Game;
using Microsoft.Win32;

namespace FmEditor.App.ViewModels;

/// <summary>One row in the player list (a read-once summary, so sorting and filtering are instant).</summary>
public sealed record PlayerRow(PlayerSummary Summary, int? Age)
{
    public string Name => Summary.Name;
    public string Club => Summary.Club;
    public string Nation => Summary.Nation;
    public string Positions => Summary.BestPositions;
    public int CA => Summary.CurrentAbility;
    public int PA => Summary.PotentialAbility;
    /// <summary>Weekly wage in the chosen currency (pounds if none), so leagues sort and compare.</summary>
    public int Wage => (int)Math.Round(Summary.WageBase * (CurrencyInfo.Preferred?.Rate ?? 1));
    public string Expires => Summary.ContractExpiry?.ToString("MM/yyyy") ?? "";

    /// <summary>The role this player suits best (among positions they can play) and its 0–100 rating. Computed once.</summary>
    public string BestRoleName { get; init; } = "";
    public double BestRoleScore { get; init; }

    /// <summary>What the list shows right now: the chosen role, or the best role when none is chosen. Set by the filter.</summary>
    public string RoleName { get; set; } = "";
    public double RoleScore { get; set; }
    public int PersonId => Summary.PersonId;
    public ShortlistMark Mark { get; } = new();
    /// <summary>Name, club and nation folded for accent-insensitive search.</summary>
    public string SearchKey { get; init; } = "";
}

public sealed record StaffRow(StaffSummary Summary, int? Age)
{
    public string Name => Summary.Name;
    public string Nation => Summary.Nation;
    public string Club => Summary.Club;
    public int PersonId => Summary.PersonId;
    public ShortlistMark Mark { get; } = new();
    /// <summary>Name, club and nation folded for accent-insensitive search.</summary>
    public string SearchKey { get; init; } = "";
}

public sealed record ClubRow(ClubSummary Summary)
{
    public string Name => Summary.Name;
    public string Nation => Summary.Nation;
    /// <summary>Balance in the club's own currency (what FM shows).</summary>
    public long Balance => Summary.Balance;
    public string Currency => Summary.Shown.Symbol;
}

public enum ViewMode { Players, Staff, Clubs }

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    public const string AnyPosition = "Any position";
    public const string BestRoleOption = "Best role";

    private GameSession? _session;
    private GameLayout? _layout;
    private List<PlayerRow> _allPlayers = [];
    private List<StaffRow> _allStaff = [];
    private List<ClubRow> _allClubs = [];
    private readonly OriginalStore _originals = new();

    [ObservableProperty] private string _status = "Start FM27, load a save, then click Attach.";
    [ObservableProperty] private bool _isBusy;

    [ObservableProperty] private ViewMode _mode = ViewMode.Players;
    public bool IsPlayersMode => Mode == ViewMode.Players;
    public bool IsStaffMode => Mode == ViewMode.Staff;
    public bool IsClubsMode => Mode == ViewMode.Clubs;
    public bool CanExport => Mode != ViewMode.Clubs;
    public bool CanShortlist => Mode != ViewMode.Clubs;
    public string SearchLabel => IsClubsMode ? "Search name or nation" : "Search name, club or nation";

    [ObservableProperty] private IReadOnlyList<PlayerRow> _players = [];
    [ObservableProperty] private PlayerRow? _selectedPlayer;
    [ObservableProperty] private IReadOnlyList<StaffRow> _staff = [];
    [ObservableProperty] private StaffRow? _selectedStaff;
    [ObservableProperty] private IReadOnlyList<ClubRow> _clubs = [];
    [ObservableProperty] private ClubRow? _selectedClub;

    /// <summary>A <see cref="PlayerEditorViewModel"/>, <see cref="StaffEditorViewModel"/> or <see cref="ClubEditorViewModel"/>.</summary>
    [ObservableProperty] private object? _editor;

    // Mass edit: one panel per mode, shown on demand.
    private MassEditViewModel? _massPlayers, _massStaff, _massClubs;
    [ObservableProperty] private bool _showMassEdit;
    public MassEditViewModel? MassEdit => Mode switch
    {
        ViewMode.Staff => _massStaff,
        ViewMode.Clubs => _massClubs,
        _ => _massPlayers,
    };

    [RelayCommand]
    private void ToggleMassEdit()
    {
        ShowMassEdit = !ShowMassEdit;
        MassEdit?.Refresh();
    }

    // Filters
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _position = AnyPosition;
    [ObservableProperty] private string _minAge = "";
    [ObservableProperty] private string _maxAge = "";
    [ObservableProperty] private string _minCa = "";
    [ObservableProperty] private string _minPa = "";
    [ObservableProperty] private string _expiresBy = "";
    [ObservableProperty] private string _selectedRole = BestRoleOption;
    [ObservableProperty] private string _minRole = "";
    [ObservableProperty] private bool _requireFit = true;

    private IReadOnlyList<CompiledRole> _roles = [];
    public IReadOnlyList<string> RoleOptions { get; } = [BestRoleOption, .. RoleCatalog.Roles.Select(r => r.Name)];

    public IReadOnlyList<string> PositionOptions { get; private set; } = [AnyPosition];

    public string ListCountText => Mode switch
    {
        ViewMode.Staff => $"{Staff.Count:N0} staff · click a column header to sort",
        ViewMode.Clubs => $"{Clubs.Count:N0} clubs · click a column header to sort",
        _ => $"{Players.Count:N0} players · click a column header to sort",
    };

    /// <summary>The save's date, estimated at attach and editable; ages are worked out against it.</summary>
    private DateOnly _gameDate = DateOnly.FromDateTime(DateTime.Today);
    [ObservableProperty] private string _gameDateText = "";

    [RelayCommand]
    private Task Attach() => AttachAsync(quiet: false);

    /// <param name="quiet">True for auto-attach: wait silently until a save has finished loading.</param>
    private async Task AttachAsync(bool quiet)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            Detach();
            if (!quiet) Status = "Attaching to FM27...";
            var sw = Stopwatch.StartNew();

            var layoutFile = GameLayout.FindLayoutFile()
                ?? throw new InvalidOperationException("No layouts/fm27-*.json found next to the app.");
            var layout = GameLayout.Load(layoutFile);
            var roles = RoleCatalog.Compile(layout);

            var (session, players, date) = await Task.Run(() =>
            {
                var s = GameSession.Attach(layout);
                // While a save is loading the player count is still moving; auto-attach waits for it to settle.
                if (quiet)
                {
                    int first = s.FindPlayers().Count;
                    Thread.Sleep(4000);
                    if (first == 0 || s.FindPlayers().Count != first)
                    {
                        s.Dispose();
                        throw new InvalidOperationException("load a save in FM27");
                    }
                }
                var summaries = PlayerIndex.Build(s.Process, layout, s.FindPlayers(), s.VtableOf(layout.Contract.ClassName!) ?? 0);
                var today = GameDate.Estimate(summaries.Select(x => x.ContractSigned)) ?? DateOnly.FromDateTime(DateTime.Today);
                var rows = summaries.Select(x => MakeRow(x, roles, today)).OrderByDescending(r => r.CA).ToList();
                return (s, rows, today);
            });

            // Offsets are per game version: editing with the wrong ones could corrupt the save.
            bool readOnly = session.IsBuildMismatch && MessageBox.Show(
                $"This FM27 is version {session.GameBuild}, but the editor's memory layout was made for {layout.Build}. " +
                "Editing may write to the wrong places.\n\nAllow editing anyway? Choose No to look without changing anything.",
                "Different game version", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes;
            if (readOnly)
            {
                session.Dispose();
                session = GameSession.Attach(layout, write: false);
                // Player objects hold the handle they were found with, so find them again on the read-only one.
                players = PlayerIndex.Build(session.Process, layout, session.FindPlayers(), session.VtableOf(layout.Contract.ClassName!) ?? 0)
                    .Select(x => MakeRow(x, roles, date)).OrderByDescending(r => r.CA).ToList();
            }

            _gameDate = date;
            GameDateText = date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

            // Before the lists are built, so every wage and balance comes out in the remembered currency.
            LoadCurrencies(session.FindCurrencies());

            _session = session;
            _layout = layout;
            _roles = roles;
            _allPlayers = players;
            var position = Position ?? AnyPosition;
            PositionOptions = [AnyPosition, .. layout.Positions.Fields.OrderBy(kv => kv.Value).Select(kv => kv.Key)];
            OnPropertyChanged(nameof(PositionOptions));
            Position = PositionOptions.Contains(position) ? position : AnyPosition;
            LoadClubNames();
            MarkShortlisted();
            ApplyFilter();
            Status = $"Attached to FM27 (layout {layout.Build}). {players.Count:N0} players loaded in {sw.Elapsed.TotalSeconds:N1}s. Loading staff...";

            // Staff load in the background so the player list is usable straight away.
            var staff = await Task.Run(() => StaffIndex.Build(session.Process, layout, session.FindStaff(), session.VtableOf(layout.Contract.ClassName!) ?? 0)
                .Select(x => new StaffRow(x, x.AgeOn(_gameDate)) { SearchKey = TextSearch.Fold($"{x.Name}\n{x.Club}\n{x.Nation}") })
                .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList());
            if (_session != session) return; // re-attached meanwhile
            _allStaff = staff;
            MarkShortlisted();

            var clubs = await Task.Run(() => ClubIndex.Build(session.Process, layout, session.FindClubs(), session.VtableOf(layout.ClubFinance.ClassName!) ?? 0)
                .Select(x => new ClubRow(x))
                .OrderByDescending(r => r.Summary.BaseBalance)
                .ToList());
            if (_session != session) return;
            _allClubs = clubs;
            CreateMassEditors();
            ApplyFilter();
            Status = $"Attached to FM27{(readOnly ? " read-only" : "")} (layout {layout.Build}). {players.Count:N0} players, {staff.Count:N0} staff and {clubs.Count:N0} clubs loaded in {sw.Elapsed.TotalSeconds:N1}s.";
        }
        catch (Exception ex)
        {
            Status = quiet ? $"Waiting for FM27: {ex.Message}" : $"Attach failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>A corrected in-game date re-ages everyone.</summary>
    partial void OnGameDateTextChanged(string value)
    {
        if (!DateOnly.TryParseExact(value.Trim(), ["d/M/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            Status = $"\"{value}\" isn't a date. Use dd/mm/yyyy.";
            return;
        }
        if (date == _gameDate) return;

        _gameDate = date;
        _allPlayers = _allPlayers.Select(r => r with { Age = r.Summary.AgeOn(date) }).ToList();
        _allStaff = _allStaff.Select(r => r with { Age = r.Summary.AgeOn(date) }).ToList();
        ApplyFilter();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnPositionChanged(string value) => ApplyFilter();
    partial void OnMinAgeChanged(string value) => ApplyFilter();
    partial void OnMaxAgeChanged(string value) => ApplyFilter();
    partial void OnMinCaChanged(string value) => ApplyFilter();
    partial void OnMinPaChanged(string value) => ApplyFilter();
    partial void OnExpiresByChanged(string value) => ApplyFilter();
    partial void OnSelectedRoleChanged(string value)
    {
        Settings.Sorting.Remove("Players"); // choosing a role ranks by it, not by the last column clicked
        ApplyFilter();
    }
    partial void OnMinRoleChanged(string value) => ApplyFilter();
    partial void OnRequireFitChanged(bool value) => ApplyFilter();

    partial void OnModeChanged(ViewMode value)
    {
        Editor = value switch
        {
            ViewMode.Staff => SelectedStaff is null ? null : OpenStaff(SelectedStaff),
            ViewMode.Clubs => SelectedClub is null ? null : OpenClub(SelectedClub),
            _ => SelectedPlayer is null ? null : OpenPlayer(SelectedPlayer),
        };
        OnPropertyChanged(nameof(IsPlayersMode));
        OnPropertyChanged(nameof(IsStaffMode));
        OnPropertyChanged(nameof(IsClubsMode));
        OnPropertyChanged(nameof(CanExport));
        OnPropertyChanged(nameof(CanShortlist));
        OnPropertyChanged(nameof(ShortlistLabel));
        OnPropertyChanged(nameof(SearchLabel));
        OnPropertyChanged(nameof(ListCountText));
        OnPropertyChanged(nameof(MassEdit));
        MassEdit?.Refresh();
    }

    /// <summary>
    /// Builds the three mass editors. Each acts on the list exactly as filtered on screen, remembers the originals so
    /// per-item Revert still works, and can undo the whole operation.
    /// </summary>
    private void CreateMassEditors()
    {
        var session = _session!;
        var layout = _layout!;

        _massPlayers = new MassEditViewModel(
            new MassEditor<Player>("players", MassFields.ForPlayers(layout),
                () => TargetPlayers.Select(r => r.Summary.Player).ToList(),
                MassFields.Snapshot, p => p.FullName,
                _originals.Remember),
            s => Status = s, () => ReloadAsync(ViewMode.Players), () => PlayerScope);

        _massStaff = new MassEditViewModel(
            new MassEditor<FmEditor.Game.Staff>("staff", MassFields.ForStaff(layout),
                () => TargetStaff.Select(r => r.Summary.Staff).ToList(),
                MassFields.Snapshot, s => s.FullName, _originals.Remember),
            s => Status = s, () => ReloadAsync(ViewMode.Staff), () => StaffScope);

        _massClubs = new MassEditViewModel(
            new MassEditor<ClubView>("clubs", MassFields.ForClubs(),
                () => Clubs.Select(r => ClubView.TryOpen(session.Journal, layout, r.Summary.Address)).OfType<ClubView>().ToList(),
                MassFields.Snapshot, c => c.Name, _originals.Remember),
            s => Status = s, () => ReloadAsync(ViewMode.Clubs));

        OnPropertyChanged(nameof(MassEdit));
    }

    /// <summary>Re-reads one list after a mass edit changed values the list shows, keeping the selection.</summary>
    private async Task ReloadAsync(ViewMode mode)
    {
        var session = _session;
        var layout = _layout;
        if (session is null || layout is null) return;

        switch (mode)
        {
            case ViewMode.Players:
            {
                nint? selected = SelectedPlayer?.Summary.Player.Address;
                var rows = await Task.Run(() => PlayerIndex.Build(session.Process, layout, session.FindPlayers(), session.VtableOf(layout.Contract.ClassName!) ?? 0)
                    .Select(x => MakeRow(x, _roles, _gameDate))
                    .OrderByDescending(r => r.CA)
                    .ToList());
                if (_session != session) return;
                _allPlayers = rows;
                MarkShortlisted();
                ApplyFilter();
                SelectedPlayer = selected is null ? null : Players.FirstOrDefault(r => r.Summary.Player.Address == selected);
                break;
            }
            case ViewMode.Clubs:
            {
                nint? selected = SelectedClub?.Summary.Address;
                var rows = await Task.Run(() => ClubIndex.Build(session.Process, layout, session.FindClubs(), session.VtableOf(layout.ClubFinance.ClassName!) ?? 0)
                    .Select(x => new ClubRow(x))
                    .OrderByDescending(r => r.Summary.BaseBalance)
                    .ToList());
                if (_session != session) return;
                _allClubs = rows;
                ApplyFilter();
                SelectedClub = selected is null ? null : Clubs.FirstOrDefault(r => r.Summary.Address == selected);
                break;
            }
            default:
                // Staff rows show nothing that a mass edit changes; just redraw the open editor.
                Editor = SelectedStaff is null ? null : OpenStaff(SelectedStaff);
                break;
        }
    }

    partial void OnSelectedPlayerChanged(PlayerRow? value)
    {
        if (IsPlayersMode) Editor = value is null ? null : OpenPlayer(value);
        OnPropertyChanged(nameof(ShortlistLabel));
        NotifyCompare();
    }

    partial void OnSelectedStaffChanged(StaffRow? value)
    {
        if (IsStaffMode) Editor = value is null ? null : OpenStaff(value);
        OnPropertyChanged(nameof(ShortlistLabel));
    }

    partial void OnSelectedClubChanged(ClubRow? value)
    {
        if (IsClubsMode) Editor = value is null ? null : OpenClub(value);
    }

    /// <summary>Builds a list row and works out the player's best role once, so filtering stays instant.</summary>
    private static PlayerRow MakeRow(PlayerSummary x, IReadOnlyList<CompiledRole> roles, DateOnly today)
    {
        var (role, score) = RoleCatalog.Best(roles, x.Attributes, x.Positions);
        return new PlayerRow(x, x.AgeOn(today))
        {
            BestRoleName = role.Name,
            BestRoleScore = score,
            RoleName = role.Name,
            RoleScore = score,
            SearchKey = TextSearch.Fold($"{x.Name}\n{x.Club}\n{x.Nation}"),
        };
    }

    private object? OpenPlayer(PlayerRow row) => Open(row.Name, () => new PlayerEditorViewModel(row.Summary, _originals, s => Status = s, _roles));
    private object? OpenStaff(StaffRow row) => Open(row.Name, () => new StaffEditorViewModel(row.Summary, _originals, s => Status = s));

    private object? OpenClub(ClubRow row) => Open(row.Name, () =>
    {
        var view = ClubView.TryOpen(_session!.Journal, _layout!, row.Summary.Address)
            ?? throw new InvalidOperationException("this club has no finance data");
        return new ClubEditorViewModel(view, _originals, s => Status = s);
    });

    private object? Open(string name, Func<object> create)
    {
        try
        {
            return create();
        }
        catch (Exception ex)
        {
            Status = $"Could not open {name}: {ex.Message}. If you loaded another save, click Attach again.";
            return null;
        }
    }

    [RelayCommand]
    private void Wonderkids()
    {
        Mode = ViewMode.Players;
        SearchText = "";
        Position = AnyPosition;
        MaxAge = "19";
        MinCa = "";
        MinPa = "150";
    }

    [RelayCommand]
    private void ClearFilters()
    {
        SearchText = "";
        Position = AnyPosition;
        MinAge = MaxAge = MinCa = MinPa = ExpiresBy = MinRole = "";
        OnlyMyClub = ShortlistOnly = false;
        ClearAttributeFilters();
        SelectedRole = BestRoleOption;
        RequireFit = true;
    }

    private void ApplyFilter()
    {
        var text = TextSearch.Fold(SearchText.Trim());
        var wanted = ActiveAttributeFilters();
        int? minAge = int.TryParse(MinAge, out var na) ? na : null;
        string myClub = OnlyMyClub ? Settings.MyClub : "";
        int? maxAge = int.TryParse(MaxAge, out var a) ? a : null;
        int? minCa = int.TryParse(MinCa, out var c) ? c : null;
        int? minPa = int.TryParse(MinPa, out var p) ? p : null;
        int? expiresBy = int.TryParse(ExpiresBy, out var eb) ? eb : null;
        int posIndex = Position is not null && _layout is not null && _layout.Positions.Fields.TryGetValue(Position, out var pi) ? pi : -1;

        bool AgeFits(int? age) => (minAge is null || age >= minAge) && (maxAge is null || age <= maxAge);

        // Role: "Best role" shows each player's own best role; a chosen role scores everyone for that role.
        double? minRole = double.TryParse(MinRole, NumberStyles.Float, CultureInfo.InvariantCulture, out var mr) ? mr : null;
        var role = SelectedRole == BestRoleOption ? null : _roles.FirstOrDefault(x => x.Name == SelectedRole);
        bool requireFit = RequireFit;
        bool RoleMatches(PlayerRow r)
        {
            if (role is null)
            {
                r.RoleName = r.BestRoleName;
                r.RoleScore = r.BestRoleScore;
                return minRole is null || r.RoleScore >= minRole;
            }
            double score = role.Rate(r.Summary.Attributes);
            r.RoleName = role.Name;
            r.RoleScore = score;
            return (!requireFit || role.Fit(r.Summary.Positions) >= RoleCatalog.MinimumFit)
                   && (minRole is null || score >= minRole);
        }

        Players = _allPlayers.Where(r =>
                r.SearchKey.Contains(text, StringComparison.Ordinal)
                && (myClub.Length == 0 || r.Club == myClub)
                && (!ShortlistOnly || r.Mark.IsSet)
                && AgeFits(r.Age)
                && (wanted.Count == 0 || (_layout is not null && AttributeFilter.Passes(wanted, r.Summary.Attributes, _layout.Attributes)))
                && (minCa is null || r.CA >= minCa)
                && (minPa is null || r.PA >= minPa)
                && (expiresBy is null || (r.Summary.ContractExpiry is { } exp && exp.Year <= expiresBy))
                && (posIndex < 0 || r.Summary.Positions[posIndex] >= 15)
                && RoleMatches(r))
            .ToList();

        // When a specific role is chosen the point is to see who is best at it, so rank by that role.
        if (role is not null) Players = Players.OrderByDescending(r => r.RoleScore).ToList();

        Staff = _allStaff.Where(r =>
                r.SearchKey.Contains(text, StringComparison.Ordinal)
                && (myClub.Length == 0 || r.Club == myClub)
                && (!ShortlistOnly || r.Mark.IsSet)
                && AgeFits(r.Age))
            .ToList();

        Clubs = _allClubs.Where(r => TextSearch.Fold($"{r.Name}\n{r.Nation}").Contains(text, StringComparison.Ordinal)).ToList();

        // The mass-edit panels describe "the list as filtered", so keep their previews in step.
        _massPlayers?.Refresh();
        _massStaff?.Refresh();
        _massClubs?.Refresh();

        OnPropertyChanged(nameof(ListCountText));
    }

    /// <summary>Exports the currently filtered staff list with their contract, attributes and personality.</summary>
    private void ExportStaffCsv()
    {
        if (_layout is null || Staff.Count == 0)
        {
            Status = "Nothing to export. Attach and pick some staff first.";
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "CSV file (*.csv)|*.csv",
            FileName = $"fm27-staff-{DateTime.Now:yyyyMMdd-HHmm}.csv",
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            File.WriteAllText(dialog.FileName, StaffCsv.Build(_layout, Staff.Select(r => (r.Summary, r.Age))),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            Status = $"Exported {Staff.Count:N0} staff to {dialog.FileName}.";
        }
        catch (Exception ex)
        {
            Status = $"Export failed: {ex.Message}";
        }
    }

    /// <summary>Exports the currently filtered player list with every attribute (1–20 scale) to CSV.</summary>
    [RelayCommand]
    private void ExportCsv()
    {
        if (IsStaffMode) ExportStaffCsv();
        else ExportPlayerCsv();
    }

    private void ExportPlayerCsv()
    {
        if (_layout is null || Players.Count == 0)
        {
            Status = "Nothing to export. Attach and pick some players first.";
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "CSV file (*.csv)|*.csv",
            FileName = $"fm27-players-{DateTime.Now:yyyyMMdd-HHmm}.csv",
        };
        if (dialog.ShowDialog() != true) return;

        var attributeNames = _layout.Attributes.Fields.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToArray();
        var positionNames = _layout.Positions.Fields.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToArray();
        var scale = _layout.Attributes.Scale;

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", new[] { "Name", "Club", "Nation", "Born", "Age", "CA", "PA", "Best positions", $"Wage {CurrencyInfo.Preferred?.Symbol ?? "GBP"}/wk", "Contract expires", "Role", "Role %" }
            .Concat(attributeNames).Concat(positionNames.Select(n => "Pos " + n))));
        foreach (var r in Players)
        {
            var cells = new List<string>
            {
                Csv(r.Name), Csv(r.Club), Csv(r.Nation),
                r.Summary.DateOfBirth?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                r.Age?.ToString(CultureInfo.InvariantCulture) ?? "",
                r.CA.ToString(CultureInfo.InvariantCulture), r.PA.ToString(CultureInfo.InvariantCulture),
                Csv(r.Positions),
                r.Wage.ToString(CultureInfo.InvariantCulture),
                r.Summary.ContractExpiry?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                Csv(r.RoleName),
                r.RoleScore.ToString("F1", CultureInfo.InvariantCulture),
            };
            cells.AddRange(r.Summary.Attributes.Select(b => Math.Clamp((b + scale / 2) / scale, 1, 20).ToString(CultureInfo.InvariantCulture)));
            cells.AddRange(r.Summary.Positions.Select(b => b.ToString(CultureInfo.InvariantCulture)));
            sb.AppendLine(string.Join(",", cells));
        }

        try
        {
            File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            Status = $"Exported {Players.Count:N0} players to {dialog.FileName}.";
        }
        catch (Exception ex)
        {
            Status = $"Export failed: {ex.Message}";
        }

        static string Csv(string s) => s.Contains(',') || s.Contains('"') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }

    private void Detach()
    {
        Editor = null;
        SelectedPlayer = null;
        SelectedStaff = null;
        SelectedClub = null;
        _session?.Dispose();
        _session = null;
        _originals.Clear();
        _allPlayers = [];
        _allStaff = [];
        _allClubs = [];
        _compareWith = null;
        Players = [];
        Staff = [];
        Clubs = [];
        _massPlayers = _massStaff = _massClubs = null;
        OnPropertyChanged(nameof(MassEdit));
    }

    public void Dispose() => Detach();
}
