// Phase 0 feasibility probe.
// Answers two questions before we invest in the editor:
//   1. Can we open the Game Pass FM27 process for read/write?
//   2. Which runtime does it use (Unity IL2CPP / Unity Mono / native)?
//
// Usage (from an *Administrator* terminal, with FM27 running):
//   dotnet run --project tools/FmEditor.Probe              -> auto-detect
//   dotnet run --project tools/FmEditor.Probe -- 12345     -> by PID
//   dotnet run --project tools/FmEditor.Probe -- fm        -> by process name

using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using FmEditor.Memory;

bool isAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
Console.WriteLine($"Running as administrator: {isAdmin}");
if (!isAdmin)
    Console.WriteLine("  ! Not elevated. Opening the game will probably fail; re-run from an Administrator terminal.\n");

var target = FindTarget(args.FirstOrDefault());
if (target is null)
{
    Console.WriteLine("Could not find FM27. Start the game, or pass the PID / process name (see Task Manager > Details).");
    Console.WriteLine("Processes with a visible window:");
    foreach (var p in Process.GetProcesses().Where(p => SafeTitle(p).Length > 0).OrderBy(p => p.ProcessName))
        Console.WriteLine($"  {p.Id,7}  {p.ProcessName,-30} \"{SafeTitle(p)}\"");
    return 1;
}

Console.WriteLine($"Target: {target.ProcessName} (PID {target.Id}) \"{SafeTitle(target)}\"\n");

// --- Question 1: can we open it? -------------------------------------------------
ProcessHandle handle;
try
{
    handle = ProcessHandle.Open(target.Id, requestWrite: true);
    Console.WriteLine("[OK]   Opened with READ + WRITE access.");
}
catch (Win32Exception ex)
{
    Console.WriteLine($"[FAIL] Read+write open failed: {ex.Message} (error {ex.NativeErrorCode})");
    try
    {
        handle = ProcessHandle.Open(target.Id, requestWrite: false);
        Console.WriteLine("[WARN] Opened READ-ONLY. Viewing will work but editing will not.");
    }
    catch (Win32Exception ex2)
    {
        Console.WriteLine($"[FAIL] Read-only open also failed: {ex2.Message} (error {ex2.NativeErrorCode})");
        Console.WriteLine("       => The process is protected. Report this result back before continuing.");
        return 2;
    }
}

using (handle)
{
    Console.WriteLine($"       Bitness: {(handle.Is32Bit ? "32-bit" : "64-bit")}");
    Console.WriteLine($"       Store package: {handle.PackageFullName ?? "<not packaged>"}");

    // --- Question 2: what runtime? ----------------------------------------------
    IReadOnlyList<ModuleInfo> modules;
    try
    {
        modules = handle.GetModules();
    }
    catch (Win32Exception ex)
    {
        Console.WriteLine($"[FAIL] Could not list modules: {ex.Message} (error {ex.NativeErrorCode})");
        return 3;
    }

    var main = modules.FirstOrDefault();
    bool Has(string n) => modules.Any(m => m.Name.Equals(n, StringComparison.OrdinalIgnoreCase));

    string runtime =
        Has("GameAssembly.dll") ? "Unity IL2CPP  (best case: class layouts can be dumped)" :
        Has("mono-2.0-bdwgc.dll") || Has("mono.dll") ? "Unity Mono    (class layouts readable from managed assemblies)" :
        Has("UnityPlayer.dll") ? "Unity (unknown scripting backend)" :
        "Native / custom engine (manual reverse engineering needed)";

    Console.WriteLine($"\n[INFO] {modules.Count} modules loaded. Runtime: {runtime}");

    if (main is not null)
    {
        Console.WriteLine($"       Main module: {main.Name} @ 0x{main.BaseAddress:X} ({main.Size / 1024 / 1024} MB)");
        Console.WriteLine($"       Path: {main.Path}");
        try
        {
            var v = FileVersionInfo.GetVersionInfo(main.Path);
            Console.WriteLine($"       File version: {v.FileVersion}  Product version: {v.ProductVersion}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"       File version: <unreadable: {ex.GetType().Name}> (expected for protected Game Pass folders)");
        }

        // Every Windows executable starts with "MZ". Reading it proves ReadProcessMemory works.
        var header = new byte[16];
        if (handle.TryReadBytes(main.BaseAddress, header))
        {
            bool mz = header[0] == 'M' && header[1] == 'Z';
            Console.WriteLine($"[{(mz ? "OK" : "WARN")}]   First bytes of main module: {Convert.ToHexString(header)} {(mz ? "(valid MZ header)" : "(unexpected)")}");
        }
        else
        {
            Console.WriteLine("[FAIL] ReadProcessMemory on the main module failed.");
        }
    }

    Console.WriteLine("\nInteresting modules:");
    string[] interesting = ["GameAssembly.dll", "UnityPlayer.dll", "mono-2.0-bdwgc.dll", "fm.exe"];
    foreach (var m in modules.Where(m => interesting.Contains(m.Name, StringComparer.OrdinalIgnoreCase) || m == main))
        Console.WriteLine($"  0x{m.BaseAddress:X16}  {m.Size,12:N0}  {m.Name}");

    Console.WriteLine("\nTip: run with --all to print every module.");
    if (args.Contains("--all"))
        foreach (var m in modules)
            Console.WriteLine($"  0x{m.BaseAddress:X16}  {m.Size,12:N0}  {m.Name}");
}

return 0;

static Process? FindTarget(string? arg)
{
    if (arg is not null && !arg.StartsWith("--"))
    {
        if (int.TryParse(arg, out int pid))
            return Process.GetProcessById(pid);
        return Process.GetProcessesByName(arg.Replace(".exe", "", StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
    }

    var all = Process.GetProcesses();
    return all.FirstOrDefault(p => SafeTitle(p).Contains("Football Manager", StringComparison.OrdinalIgnoreCase))
        ?? all.FirstOrDefault(p => p.ProcessName.Equals("fm", StringComparison.OrdinalIgnoreCase))
        ?? all.FirstOrDefault(p => p.ProcessName.StartsWith("fm27", StringComparison.OrdinalIgnoreCase)
                                || p.ProcessName.Contains("FootballManager", StringComparison.OrdinalIgnoreCase));
}

static string SafeTitle(Process p)
{
    try { return p.MainWindowTitle ?? ""; } catch { return ""; }
}
