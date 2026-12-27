namespace MWatch.Services;

/// <summary>
/// Keeps MWatch's own overlay windows directly above the game window, so that any window covering the game covers them too.
/// Only the overlay is moved (SetWindowPos on our own window): the game gets no owner, parent, message or hook.
/// </summary>
internal static class OverlayZ
{
    private static readonly HashSet<IntPtr> Ours = [];

    public static void Add(IntPtr overlay) { lock (Ours) Ours.Add(overlay); }
    public static void Remove(IntPtr overlay) { lock (Ours) Ours.Remove(overlay); }

    /// <summary>Shows the overlay (without focus) and puts it just above <paramref name="game"/>.</summary>
    public static void Place(IntPtr overlay, IntPtr game)
    {
        const uint Keep = Win32.SWP_NOACTIVATE | Win32.SWP_NOMOVE | Win32.SWP_NOSIZE;
        bool gameTop = Win32.IsTopmost(game);
        var (move, after) = Decide(overlay, game, gameTop);
        if (move == ZOrderRule.Move.After) Win32.SetWindowPos(overlay, after, 0, 0, 0, 0, Keep);
        else if (move == ZOrderRule.Move.TopOfBand)
        {
            if (gameTop) Win32.SetWindowPos(overlay, Win32.HWND_TOPMOST, 0, 0, 0, 0, Keep);
            else
            {
                if (Win32.IsTopmost(overlay)) Win32.SetWindowPos(overlay, Win32.HWND_NOTOPMOST, 0, 0, 0, 0, Keep);
                Win32.SetWindowPos(overlay, Win32.HWND_TOP, 0, 0, 0, 0, Keep);
                // Windows may refuse "top" to a background program while the game has the focus; through the topmost band it does not
                if (Win32.GetForegroundWindow() == game && Decide(overlay, game, gameTop).Move != ZOrderRule.Move.None)
                {
                    Win32.SetWindowPos(overlay, Win32.HWND_TOPMOST, 0, 0, 0, 0, Keep);
                    Win32.SetWindowPos(overlay, Win32.HWND_NOTOPMOST, 0, 0, 0, 0, Keep);
                }
            }
        }
        if (!Win32.IsWindowVisible(overlay)) Win32.ShowWindow(overlay, Win32.SW_SHOWNOACTIVATE);
    }

    private static (ZOrderRule.Move Move, IntPtr After) Decide(IntPtr overlay, IntPtr game, bool gameTopmost)
    {
        var above = new List<ZWin>();
        for (var h = Win32.GetWindow(game, Win32.GW_HWNDPREV); h != IntPtr.Zero && above.Count < 2000; h = Win32.GetWindow(h, Win32.GW_HWNDPREV))
            above.Add(new ZWin(h, Win32.IsWindowVisible(h), Win32.IsTopmost(h)));
        lock (Ours) return ZOrderRule.Decide(above, overlay, Ours, Win32.IsTopmost(overlay), gameTopmost);
    }
}

/// <summary>
/// Tells an overlay at once when the window in front changes, or the game is moved, resized, minimised or restored
/// (SetWinEventHook, out of context). Create and dispose it on the overlay's window thread; the 500 ms timer stays as the fallback.
/// </summary>
internal sealed class GameEvents : IDisposable
{
    /// <summary>The timer that looks once more shortly after an event, when Windows has finished restacking.</summary>
    public const int SettleTimer = 9;
    private const int QuickTimer = 10, QuickMs = 16;
    private delegate void TimerProc(IntPtr hwnd, uint msg, UIntPtr id, uint time);
    private readonly TimerProc _quick;   // held: Windows calls it through a pointer
    private readonly IntPtr _overlay;
    private readonly Func<IntPtr> _game;
    private readonly Action _follow;
    private readonly Win32.WinEventProc _proc;
    private IntPtr _system, _object;
    private uint _pid;

    public GameEvents(IntPtr overlay, Func<IntPtr> game, Action follow)
    {
        _overlay = overlay; _game = game; _follow = follow; _proc = OnEvent; _quick = OnQuick;
        OverlayZ.Add(overlay);
        _system = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, _proc, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
    }

    /// <summary>Called after every follow: move and resize events are asked for the game's process only.</summary>
    public void Watch()
    {
        uint pid = 0;
        if (_game() is var g && g != IntPtr.Zero) _ = Win32.GetWindowThreadProcessId(g, out pid);
        if (pid == _pid) return;
        if (_object != IntPtr.Zero) Win32.UnhookWinEvent(_object);
        _object = IntPtr.Zero; _pid = pid;
        if (pid != 0) _object = Win32.SetWinEventHook(Win32.EVENT_OBJECT_SHOW, Win32.EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _proc, pid, 0, Win32.WINEVENT_OUTOFCONTEXT);
    }

    private void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (ev >= Win32.EVENT_OBJECT_SHOW && (idObject != 0 || hwnd != _game())) return;
        // an exception leaving a callback ends the process
        try
        {
            _follow(); Win32.SetTimer(_overlay, SettleTimer, 80, IntPtr.Zero);
            // the game is raised just after its foreground event: one more look a frame later, or the overlay stays behind until the settle timer
            if (ev == Win32.EVENT_SYSTEM_FOREGROUND) Win32.SetTimer(_overlay, QuickTimer, QuickMs, System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(_quick));
        }
        catch (Exception ex) when (ex is ArgumentException or System.Runtime.InteropServices.ExternalException or InvalidOperationException or OutOfMemoryException) { }
    }

    private void OnQuick(IntPtr hwnd, uint msg, UIntPtr id, uint time)
    {
        Win32.KillTimer(hwnd, QuickTimer);
        try { _follow(); }
        catch (Exception ex) when (ex is ArgumentException or System.Runtime.InteropServices.ExternalException or InvalidOperationException or OutOfMemoryException) { }
    }

    public void Dispose()
    {
        if (_system != IntPtr.Zero) Win32.UnhookWinEvent(_system);
        if (_object != IntPtr.Zero) Win32.UnhookWinEvent(_object);
        _system = _object = IntPtr.Zero;
        OverlayZ.Remove(_overlay);
    }
}
