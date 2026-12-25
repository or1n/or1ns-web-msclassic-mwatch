namespace MWatch.Services;

/// <summary>Finds the game window: visible, the title contains the configured text, and it belongs to the game's process. Only names are listed; the game is not opened.</summary>
internal static class GameWindow
{
    private static readonly object Lock = new();
    private static (IntPtr Window, uint Pid, bool IsGame) _last;

    public static bool Is(IntPtr h, string part)
    {
        if (h == IntPtr.Zero) return false;
        _ = Win32.GetWindowThreadProcessId(h, out var pid);
        // MWatch's own windows are never the game (and reading their titles would wait for the window thread that owns them)
        if (pid == Environment.ProcessId || !GameMatch.Title(Win32.TitleOf(h), part)) return false;
        lock (Lock) if (_last.Window == h && _last.Pid == pid) return _last.IsGame;
        bool game = GameMatch.Is(Win32.TitleOf(h), ProcessNameOf(pid), part);
        lock (Lock) _last = (h, pid, game);
        return game;
    }

    private static string? ProcessNameOf(uint pid)
    {
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); return p.ProcessName; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return null; }
    }

    /// <summary>The biggest game window, or zero.</summary>
    public static IntPtr Find(string part)
    {
        if (string.IsNullOrWhiteSpace(part)) return IntPtr.Zero;
        IntPtr best = IntPtr.Zero; long bestArea = 0;
        Win32.EnumWindows((h, _) =>
        {
            if (!Win32.IsWindowVisible(h) || !Is(h, part) || !Win32.GetClientRect(h, out var rc)) return true;
            long area = (long)(rc.Right - rc.Left) * (rc.Bottom - rc.Top);
            if (best == IntPtr.Zero || area > bestArea) { bestArea = area; best = h; }
            return true;
        }, IntPtr.Zero);
        return best;
    }
}
