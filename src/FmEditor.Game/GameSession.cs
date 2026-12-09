using System.Runtime.InteropServices;
using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>An attached, running FM27: process handle + layout + the vtables used to find objects.</summary>
public sealed class GameSession : IDisposable
{
    public ProcessHandle Process { get; }
    public GameLayout Layout { get; }
    public ModuleInfo Module { get; }
    public nint PlayerVtable { get; }
    public nint PlayingDataVtable { get; }

    private GameSession(ProcessHandle process, GameLayout layout, ModuleInfo module, nint playerVtable, nint playingDataVtable)
    {
        Process = process;
        Layout = layout;
        Module = module;
        PlayerVtable = playerVtable;
        PlayingDataVtable = playingDataVtable;
    }

    /// <summary>Opens FM27 and locates the classes we need. Throws with a readable message on failure.</summary>
    public static GameSession Attach(GameLayout layout, string? processHint = null, bool write = true)
    {
        var process = GameLocator.Find(processHint)
            ?? throw new InvalidOperationException("FM27 is not running.");

        var handle = ProcessHandle.Open(process.Id, write);
        try
        {
            var module = handle.FindModule(layout.Module)
                ?? throw new InvalidOperationException($"{layout.Module} is not loaded yet. Load a save first.");

            var rtti = RttiLocator.Load(handle, module);
            var playerVtable = rtti.FindVtable(layout.Player.ClassName!)
                ?? throw new InvalidOperationException($"Could not find {layout.Player.ClassName}. Unsupported game version?");
            var playingVtable = rtti.FindVtable(layout.PlayingData.ClassName!)
                ?? throw new InvalidOperationException($"Could not find {layout.PlayingData.ClassName}. Unsupported game version?");

            return new GameSession(handle, layout, module, playerVtable, playingVtable);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Lists every player in the loaded save by scanning the heap for the ACTUAL_PLAYER vtable,
    /// keeping only objects whose embedded PLAYING_DATA also checks out (filters stale copies).
    /// </summary>
    public IReadOnlyList<Player> FindPlayers()
    {
        var regions = Process.GetWritableRegions().Where(r => r.Type == RegionType.Private).ToList();
        long target = PlayerVtable;
        long playingTarget = PlayingDataVtable;
        int playingOffset = Layout.Player["playingData"];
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

                    // The embedded PLAYING_DATA must be in place, or this is not a real player.
                    int pd = i + playingOffset / 8;
                    bool ok = pd < qwords.Length
                        ? qwords[pd] == playingTarget
                        : Process.Read<long>(address + playingOffset) == playingTarget;
                    if (ok) lock (found) found.Add(address);
                }
            }
            return buffer;
        }, _ => { });

        return found.Order().Select(a => new Player(Process, Layout, a)).ToList();
    }

    public void Dispose() => Process.Dispose();
}
