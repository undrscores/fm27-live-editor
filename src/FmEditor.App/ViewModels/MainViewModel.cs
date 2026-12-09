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
    public int PersonId => Summary.PersonId;
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    public const string AnyPosition = "Any position";

    private GameSession? _session;
    private GameLayout? _layout;
    private List<PlayerRow> _allPlayers = [];
    private readonly OriginalValues _originals = new();

    [ObservableProperty] private string _status = "Start FM27, load a save, then click Attach.";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private IReadOnlyList<PlayerRow> _players = [];
    [ObservableProperty] private PlayerRow? _selectedPlayer;
    [ObservableProperty] private PlayerEditorViewModel? _editor;

    // Filters
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _position = AnyPosition;
    [ObservableProperty] private string _maxAge = "";
    [ObservableProperty] private string _minCa = "";
    [ObservableProperty] private string _minPa = "";

    public IReadOnlyList<string> PositionOptions { get; private set; } = [AnyPosition];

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

            var (session, rows) = await Task.Run(() =>
            {
                var s = GameSession.Attach(layout);
                var summaries = PlayerIndex.Build(s.Process, layout, s.FindPlayers());
                var list = summaries
                    .Select(x => new PlayerRow(x, x.AgeOn(AgeReference)))
                    .OrderByDescending(r => r.CA)
                    .ToList();
                return (s, list);
            });

            _session = session;
            _layout = layout;
            _allPlayers = rows;
            PositionOptions = [AnyPosition, .. layout.Positions.Fields.OrderBy(kv => kv.Value).Select(kv => kv.Key)];
            OnPropertyChanged(nameof(PositionOptions));
            ApplyFilter();
            Status = $"Attached to FM27 (layout {layout.Build}). {rows.Count:N0} players loaded in {sw.Elapsed.TotalSeconds:N1}s.";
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

    partial void OnSelectedPlayerChanged(PlayerRow? value)
    {
        try
        {
            Editor = value is null ? null : new PlayerEditorViewModel(value.Summary, _originals, s => Status = s);
        }
        catch (Exception ex)
        {
            Editor = null;
            Status = $"Could not open {value?.Name}: {ex.Message}. If you loaded another save, click Attach again.";
        }
    }

    [RelayCommand]
    private void Wonderkids()
    {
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
        MaxAge = MinCa = MinPa = "";
    }

    private void ApplyFilter()
    {
        var text = SearchText.Trim();
        int? maxAge = int.TryParse(MaxAge, out var a) ? a : null;
        int? minCa = int.TryParse(MinCa, out var c) ? c : null;
        int? minPa = int.TryParse(MinPa, out var p) ? p : null;
        int posIndex = Position != AnyPosition && _layout is not null && _layout.Positions.Fields.TryGetValue(Position, out var pi) ? pi : -1;

        Players = _allPlayers.Where(r =>
                (text.Length == 0
                 || r.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                 || r.Club.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                 || r.Nation.Contains(text, StringComparison.CurrentCultureIgnoreCase))
                && (maxAge is null || (r.Age is { } age && age <= maxAge))
                && (minCa is null || r.CA >= minCa)
                && (minPa is null || r.PA >= minPa)
                && (posIndex < 0 || r.Summary.Positions[posIndex] >= 15))
            .ToList();
    }

    /// <summary>Exports the currently filtered list with every attribute (1–20 scale) to CSV.</summary>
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
        sb.AppendLine(string.Join(",", new[] { "Name", "Club", "Nation", "Born", "Age", "CA", "PA", "Best positions" }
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
        _session?.Dispose();
        _session = null;
        _allPlayers = [];
        Players = [];
    }

    public void Dispose() => Detach();
}
