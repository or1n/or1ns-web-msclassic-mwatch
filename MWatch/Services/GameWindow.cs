namespace MWatch.Services;

/// <summary>The window MWatch picked, for the settings window and for the Maple Watch page.</summary>
internal sealed record GamePick(IntPtr Window, string Title, string Class, string Exe, int Rank, int Width, int Height);

/// <summary>
/// Finds the game window: visible, the title contains the configured text, and its program is MapleStory Classic (or the one named in the
/// settings). Windows are only listed and measured, and the program's path is asked from Windows: the game is not opened.
/// </summary>
internal static class GameWindow
{
    private static readonly object Lock = new();
    private static (IntPtr Window, uint Pid, string? Process, string? Path) _last;
    private static volatile string _wanted = "";

    /// <summary>The setting "game program": empty for automatic, else an exe name or the end of its path.</summary>
    public static string Wanted { get => _wanted; set => _wanted = (value ?? "").Trim(); }

    public static bool Is(IntPtr h, string part) => Rank(h, part) > 0;

    private static int Rank(IntPtr h, string part)
    {
        if (h == IntPtr.Zero) return 0;
        _ = Win32.GetWindowThreadProcessId(h, out var pid);
        // MWatch's own windows are never the game (and reading their titles would wait for the window thread that owns them)
        if (pid == Environment.ProcessId) return 0;
        var title = Win32.TitleOf(h);
        if (!GameMatch.Title(title, part)) return 0;
        var (process, path) = ProgramOf(h, pid);
        return GameMatch.Rank(title, process, path, part, Wanted);
    }

    private static (string? Process, string? Path) ProgramOf(IntPtr h, uint pid)
    {
        lock (Lock) if (_last.Window == h && _last.Pid == pid) return (_last.Process, _last.Path);
        var path = Win32.ImagePathOf(pid);
        var process = path is null ? ProcessNameOf(pid) : System.IO.Path.GetFileNameWithoutExtension(path);
        lock (Lock) _last = (h, pid, process, path);
        return (process, path);
    }

    private static string? ProcessNameOf(uint pid)
    {
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); return p.ProcessName; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return null; }
    }

    /// <summary>The best game window (the surest program match, then a main window before a dialog, then the biggest), or zero.</summary>
    public static IntPtr Find(string part)
    {
        if (string.IsNullOrWhiteSpace(part)) return IntPtr.Zero;
        IntPtr best = IntPtr.Zero; (int Rank, int Main, long Area) top = default;
        Win32.EnumWindows((h, _) =>
        {
            if (!Win32.IsWindowVisible(h)) return true;
            int rank = Rank(h, part);
            if (rank == 0 || !Win32.GetClientRect(h, out var rc)) return true;
            var score = (rank, Win32.GetWindow(h, Win32.GW_OWNER) == IntPtr.Zero ? 1 : 0, (long)(rc.Right - rc.Left) * (rc.Bottom - rc.Top));
            if (best == IntPtr.Zero || score.CompareTo(top) > 0) { top = score; best = h; }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    /// <summary>What was picked, or null when the window is gone or no longer matches.</summary>
    public static GamePick? Describe(IntPtr h, string part)
    {
        int rank = Rank(h, part);
        if (rank == 0 || !Win32.GetClientRect(h, out var rc)) return null;
        _ = Win32.GetWindowThreadProcessId(h, out var pid);
        var (process, path) = ProgramOf(h, pid);
        var exe = path is null ? process + ".exe" : System.IO.Path.GetFileName(path);
        return new GamePick(h, Win32.TitleOf(h), Win32.ClassOf(h), exe, rank, rc.Right, rc.Bottom);
    }
}
