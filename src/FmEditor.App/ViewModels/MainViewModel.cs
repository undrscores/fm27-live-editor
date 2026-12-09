using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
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
    /// <summary>Weekly wage in the base currency (GBP), for sorting and comparing across leagues.</summary>
    public int Wage => Summary.WageBase;
    public string Expires => Summary.ContractExpiry?.ToString("MM/yyyy") ?? "";
    public int PersonId => Summary.PersonId;
}

public sealed record StaffRow(StaffSummary Summary, int? Age)
{
    public string Name => Summary.Name;
    public string Nation => Summary.Nation;
    public int PersonId => Summary.PersonId;
}

public sealed record ClubRow(ClubSummary Summary)
{
    public string Name => Summary.Name;
    public string Nation => Summary.Nation;
    /// <summary>Balance in the club's own currency (what FM shows).</summary>
    public long Balance => Summary.Balance;
    public string Currency => Summary.Currency.Symbol;
}

public enum ViewMode { Players, Staff, Clubs }

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    public const string AnyPosition = "Any position";

    private GameSession? _session;
    private GameLayout? _layout;
    private List<PlayerRow> _allPlayers = [];
    private List<StaffRow> _allStaff = [];
    private List<ClubRow> _allClubs = [];
    private readonly OriginalValues _originals = new();

    [ObservableProperty] private string _status = "Start FM27, load a save, then click Attach.";
    [ObservableProperty] private bool _isBusy;

    [ObservableProperty] private ViewMode _mode = ViewMode.Players;
    public bool IsPlayersMode => Mode == ViewMode.Players;
    public bool IsStaffMode => Mode == ViewMode.Staff;
    public bool IsClubsMode => Mode == ViewMode.Clubs;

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
    [ObservableProperty] private string _maxAge = "";
    [ObservableProperty] private string _minCa = "";
    [ObservableProperty] private string _minPa = "";
    [ObservableProperty] private string _expiresBy = "";

    public IReadOnlyList<string> PositionOptions { get; private set; } = [AnyPosition];

    public string ListCountText => Mode switch
    {
        ViewMode.Staff => $"{Staff.Count:N0} staff · click a column header to sort",
        ViewMode.Clubs => $"{Clubs.Count:N0} clubs · click a column header to sort",
        _ => $"{Players.Count:N0} players · click a column header to sort",
    };

    /// <summary>Ages are worked out against today's date; FM's in-game date may differ a little.</summary>
    private static DateOnly AgeReference => DateOnly.FromDateTime(DateTime.Today);

    [RelayCommand]
    private async Task AttachAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            Detach();
            Status = "Attaching to FM27...";
            var sw = Stopwatch.StartNew();

            var layoutFile = GameLayout.FindLayoutFile()
                ?? throw new InvalidOperationException("No layouts/fm27-*.json found next to the app.");
            var layout = GameLayout.Load(layoutFile);

            var (session, players) = await Task.Run(() =>
            {
                var s = GameSession.Attach(layout);
                var rows = PlayerIndex.Build(s.Process, layout, s.FindPlayers(), s.VtableOf(layout.Contract.ClassName!) ?? 0)
                    .Select(x => new PlayerRow(x, x.AgeOn(AgeReference)))
                    .OrderByDescending(r => r.CA)
                    .ToList();
                return (s, rows);
            });

            _session = session;
            _layout = layout;
            _allPlayers = players;
            PositionOptions = [AnyPosition, .. layout.Positions.Fields.OrderBy(kv => kv.Value).Select(kv => kv.Key)];
            OnPropertyChanged(nameof(PositionOptions));
            ApplyFilter();
            Status = $"Attached to FM27 (layout {layout.Build}). {players.Count:N0} players loaded in {sw.Elapsed.TotalSeconds:N1}s. Loading staff...";

            // Staff load in the background so the player list is usable straight away.
            var staff = await Task.Run(() => StaffIndex.Build(session.Process, layout, session.FindStaff())
                .Select(x => new StaffRow(x, x.AgeOn(AgeReference)))
                .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList());
            if (_session != session) return; // re-attached meanwhile
            _allStaff = staff;

            var clubs = await Task.Run(() => ClubIndex.Build(session.Process, layout, session.FindClubs(), session.VtableOf(layout.ClubFinance.ClassName!) ?? 0)
                .Select(x => new ClubRow(x))
                .OrderByDescending(r => r.Summary.BaseBalance)
                .ToList());
            if (_session != session) return;
            _allClubs = clubs;
            CreateMassEditors();
            ApplyFilter();
            Status = $"Attached to FM27 (layout {layout.Build}). {players.Count:N0} players, {staff.Count:N0} staff and {clubs.Count:N0} clubs loaded in {sw.Elapsed.TotalSeconds:N1}s.";
        }
        catch (Exception ex)
        {
            Status = $"Attach failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnPositionChanged(string value) => ApplyFilter();
    partial void OnMaxAgeChanged(string value) => ApplyFilter();
    partial void OnMinCaChanged(string value) => ApplyFilter();
    partial void OnMinPaChanged(string value) => ApplyFilter();
    partial void OnExpiresByChanged(string value) => ApplyFilter();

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
                () => Players.Select(r => r.Summary.Player).ToList(),
                MassFields.Snapshot, p => p.FullName,
                p => { _originals.Capture(p); ContractViewModel.CaptureOriginal(p.Contract); }),
            s => Status = s, () => ReloadAsync(ViewMode.Players));

        _massStaff = new MassEditViewModel(
            new MassEditor<FmEditor.Game.Staff>("staff", MassFields.ForStaff(),
                () => Staff.Select(r => r.Summary.Staff).ToList(),
                MassFields.Snapshot, s => s.FullName, StaffEditorViewModel.CaptureOriginal),
            s => Status = s, () => ReloadAsync(ViewMode.Staff));

        _massClubs = new MassEditViewModel(
            new MassEditor<ClubView>("clubs", MassFields.ForClubs(),
                () => Clubs.Select(r => ClubView.TryOpen(session.Process, layout, r.Summary.Address)).OfType<ClubView>().ToList(),
                MassFields.Snapshot, c => c.Name, ClubEditorViewModel.CaptureOriginal),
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
                    .Select(x => new PlayerRow(x, x.AgeOn(AgeReference)))
                    .OrderByDescending(r => r.CA)
                    .ToList());
                if (_session != session) return;
                _allPlayers = rows;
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
    }

    partial void OnSelectedStaffChanged(StaffRow? value)
    {
        if (IsStaffMode) Editor = value is null ? null : OpenStaff(value);
    }

    partial void OnSelectedClubChanged(ClubRow? value)
    {
        if (IsClubsMode) Editor = value is null ? null : OpenClub(value);
    }

    private object? OpenPlayer(PlayerRow row) => Open(row.Name, () => new PlayerEditorViewModel(row.Summary, _originals, s => Status = s));
    private object? OpenStaff(StaffRow row) => Open(row.Name, () => new StaffEditorViewModel(row.Summary, s => Status = s));

    private object? OpenClub(ClubRow row) => Open(row.Name, () =>
    {
        var view = ClubView.TryOpen(_session!.Process, _layout!, row.Summary.Address)
            ?? throw new InvalidOperationException("this club has no finance data");
        return new ClubEditorViewModel(view, s => Status = s);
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
        MaxAge = MinCa = MinPa = ExpiresBy = "";
    }

    private void ApplyFilter()
    {
        var text = SearchText.Trim();
        int? maxAge = int.TryParse(MaxAge, out var a) ? a : null;
        int? minCa = int.TryParse(MinCa, out var c) ? c : null;
        int? minPa = int.TryParse(MinPa, out var p) ? p : null;
        int? expiresBy = int.TryParse(ExpiresBy, out var eb) ? eb : null;
        int posIndex = Position != AnyPosition && _layout is not null && _layout.Positions.Fields.TryGetValue(Position, out var pi) ? pi : -1;

        bool Matches(string name, string nation, string club = "") =>
            text.Length == 0
            || name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
            || club.Contains(text, StringComparison.CurrentCultureIgnoreCase)
            || nation.Contains(text, StringComparison.CurrentCultureIgnoreCase);

        Players = _allPlayers.Where(r =>
                Matches(r.Name, r.Nation, r.Club)
                && (maxAge is null || (r.Age is { } age && age <= maxAge))
                && (minCa is null || r.CA >= minCa)
                && (minPa is null || r.PA >= minPa)
                && (expiresBy is null || (r.Summary.ContractExpiry is { } exp && exp.Year <= expiresBy))
                && (posIndex < 0 || r.Summary.Positions[posIndex] >= 15))
            .ToList();

        Staff = _allStaff.Where(r =>
                Matches(r.Name, r.Nation)
                && (maxAge is null || (r.Age is { } age && age <= maxAge)))
            .ToList();

        Clubs = _allClubs.Where(r => Matches(r.Name, r.Nation)).ToList();

        // The mass-edit panels describe "the list as filtered", so keep their previews in step.
        _massPlayers?.Refresh();
        _massStaff?.Refresh();
        _massClubs?.Refresh();

        OnPropertyChanged(nameof(ListCountText));
    }

    /// <summary>Exports the currently filtered player list with every attribute (1–20 scale) to CSV.</summary>
    [RelayCommand]
    private void ExportCsv()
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
        sb.AppendLine(string.Join(",", new[] { "Name", "Club", "Nation", "Born", "Age", "CA", "PA", "Best positions", "Wage GBP/wk", "Contract expires" }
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
            };
            cells.AddRange(r.Summary.Attributes.Select(b => Math.Clamp((b + scale / 2) / scale, 1, 20).ToString(CultureInfo.InvariantCulture)));
            cells.AddRange(r.Summary.Positions.Select(b => b.ToString(CultureInfo.InvariantCulture)));
            sb.AppendLine(string.Join(",", cells));
        }

        File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Status = $"Exported {Players.Count:N0} players to {dialog.FileName}.";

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
        _allPlayers = [];
        _allStaff = [];
        _allClubs = [];
        Players = [];
        Staff = [];
        Clubs = [];
        _massPlayers = _massStaff = _massClubs = null;
        OnPropertyChanged(nameof(MassEdit));
    }

    public void Dispose() => Detach();
}
