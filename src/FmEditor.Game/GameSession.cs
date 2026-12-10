using System.Runtime.InteropServices;
using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>An attached, running FM27: process handle + layout + the vtables used to find objects.</summary>
public sealed class GameSession : IDisposable
{
    private readonly Dictionary<string, nint> _vtables;

    public ProcessHandle Process { get; }

    /// <summary>What players, staff and clubs write through, so edits can be undone.</summary>
    public WriteJournal Journal { get; }
    public GameLayout Layout { get; }
    public ModuleInfo Module { get; }

    /// <summary>The running game's version, e.g. "0.9.2667.0"; null when it can't be told (not a Store package).</summary>
    public string? GameBuild => BuildFromPackage(Process.PackageFullName);

    /// <summary>True when the game is known to be a different version from the one the layout was made for.</summary>
    public bool IsBuildMismatch => GameBuild is { } build && build != Layout.Build && !Layout.AlsoVerified.Contains(build);

    /// <summary>"Name_0.9.2667.0_x64__publisher" → "0.9.2667.0".</summary>
    public static string? BuildFromPackage(string? packageFullName) =>
        packageFullName?.Split('_') is [_, var version, ..] ? version : null;

    public nint PlayerVtable => _vtables[Layout.Player.ClassName!];
    public nint PlayingDataVtable => _vtables[Layout.PlayingData.ClassName!];

    private GameSession(ProcessHandle process, GameLayout layout, ModuleInfo module, Dictionary<string, nint> vtables)
    {
        Process = process;
        Journal = new WriteJournal(process);
        Layout = layout;
        Module = module;
        _vtables = vtables;
    }

    /// <summary>
    /// Opens FM27 and locates the classes we need (plus any <paramref name="extraClasses"/>).
    /// Throws with a readable message on failure.
    /// </summary>
    public static GameSession Attach(GameLayout layout, string? processHint = null, bool write = true, params string[] extraClasses)
    {
        var process = GameLocator.Find(processHint)
            ?? throw new InvalidOperationException("FM27 is not running.");

        var handle = ProcessHandle.Open(process.Id, write);
        try
        {
            var module = handle.FindModule(layout.Module)
                ?? throw new InvalidOperationException($"{layout.Module} is not loaded yet. Load a save first.");

            var rtti = RttiLocator.Load(handle, module);
            var vtables = new Dictionary<string, nint>();
            string[] required = [layout.Player.ClassName!, layout.PlayingData.ClassName!];
            foreach (var cls in required.Concat(extraClasses).Concat(layout.OptionalClasses).Distinct())
            {
                if (rtti.FindVtable(cls) is { } vt) vtables[cls] = vt;
                else if (required.Contains(cls))
                    throw new InvalidOperationException($"Could not find {cls}. Unsupported game version?");
            }

            return new GameSession(handle, layout, module, vtables);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    public bool HasClass(string className) => _vtables.ContainsKey(className);

    public nint? VtableOf(string className) => _vtables.TryGetValue(className, out var v) ? v : null;

    /// <summary>
    /// Finds every live object of a class by scanning the heap for its primary vtable. Optionally checks that
    /// an embedded sub-object's vtable sits at <paramref name="checkOffset"/> (filters stale copies).
    /// </summary>
    public IReadOnlyList<nint> FindObjects(nint vtable, int checkOffset = -1, nint checkVtable = 0)
    {
        var regions = Process.GetWritableRegions().Where(r => r.Type == RegionType.Private).ToList();
        long target = vtable;
        var found = new List<nint>();
        const int chunk = 4 * 1024 * 1024;

        Parallel.ForEach(regions, () => new byte[chunk], (region, _, buffer) =>
        {
            for (long offset = 0; offset < region.Size; offset += chunk)
            {
                int length = (int)Math.Min(chunk, region.Size - offset);
                var span = buffer.AsSpan(0, length);
                if (!Process.TryReadBytes(region.BaseAddress + (nint)offset, span)) continue;

                var qwords = MemoryMarshal.Cast<byte, long>(span[..(length & ~7)]);
                for (int i = 0; i < qwords.Length; i++)
                {
                    if (qwords[i] != target) continue;
                    nint address = region.BaseAddress + (nint)offset + i * 8;
                    if (checkOffset >= 0)
                    {
                        int j = i + checkOffset / 8;
                        long sub = j < qwords.Length ? qwords[j] : Process.Read<long>(address + checkOffset);
                        if (sub != checkVtable) continue;
                    }
                    lock (found) found.Add(address);
                }
            }
            return buffer;
        }, _ => { });

        found.Sort();
        return found;
    }

    /// <summary>Lists every player in the loaded save.</summary>
    public IReadOnlyList<Player> FindPlayers() =>
        FindObjects(PlayerVtable, Layout.Player["playingData"], PlayingDataVtable)
            .Select(a => new Player(Journal, Layout, a))
            .ToList();

    /// <summary>
    /// Lists staff / non-players: every db::NON_PLAYING_DATA sits at a fixed offset inside its owner,
    /// so the owner starts that many bytes earlier. Unnamed placeholder records are skipped.
    /// </summary>
    public IReadOnlyList<Staff> FindStaff()
    {
        if (Layout.NonPlayingData.ClassName is not { } cls || VtableOf(cls) is not { } vt) return [];
        int embed = Layout.Staff["nonPlayingData"];
        return FindObjects(vt)
            .Select(a => new Staff(Journal, Layout, a - embed))
            .Where(s => s.LastName.Length > 0)
            .ToList();
    }

    /// <summary>Lists every club object (24k in a full database: men's and women's clubs and national teams' clubs).</summary>
    public IReadOnlyList<nint> FindClubs() =>
        Layout.Club.ClassName is { } cls && VtableOf(cls) is { } vt ? FindObjects(vt) : [];

    /// <summary>Every currency the game knows, one per name, with its rate against the stored base currency.</summary>
    public IReadOnlyList<CurrencyInfo> FindCurrencies() =>
        Layout.Currency.ClassName is { } cls && VtableOf(cls) is { } vt
            ? FindObjects(vt).Select(a => CurrencyInfo.FromRecord(Process, Layout, a))
                .Where(c => c.Name.Length > 0).DistinctBy(c => c.Name).OrderBy(c => c.Name).ToList()
            : [];

    public void Dispose() => Process.Dispose();
}
