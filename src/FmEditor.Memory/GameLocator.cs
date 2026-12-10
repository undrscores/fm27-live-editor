using System.Diagnostics;

namespace FmEditor.Memory;

/// <summary>Finds the running Football Manager process.</summary>
public static class GameLocator
{
    /// <param name="hint">Optional PID or process name; null = auto-detect.</param>
    public static Process? Find(string? hint = null)
    {
        if (!string.IsNullOrEmpty(hint))
        {
            if (int.TryParse(hint, out int pid))
            {
                try { return Process.GetProcessById(pid); } catch (ArgumentException) { return null; }
            }
            return Process.GetProcessesByName(hint.Replace(".exe", "", StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
        }

        var all = Process.GetProcesses();
        return all.FirstOrDefault(p => p.ProcessName.Equals("fm", StringComparison.OrdinalIgnoreCase))
            ?? all.FirstOrDefault(p => WindowTitle(p).Contains("Football Manager", StringComparison.OrdinalIgnoreCase));
    }

    public static string WindowTitle(Process p)
    {
        try { return p.MainWindowTitle ?? ""; } catch { return ""; }
    }
}
