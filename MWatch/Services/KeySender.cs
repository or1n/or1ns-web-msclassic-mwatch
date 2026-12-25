using System.Runtime.InteropServices;

namespace MWatch.Services;

/// <summary>
/// Sends a key press the owner's rule asked for (W3). OFF by default. A press goes out only when ALL of these hold:
/// the master switch is on, the rule id is on the owner's allow list, the game window is the foreground window, the rule's cool-down
/// and the per-minute cap allow it, and the panic key was not pressed. Every request, sent or refused, is written to a visible log.
/// Honest limits: SendInput is software input. The game can see that it is injected (the LLKHF_INJECTED flag) and may filter it.
/// Hardware-level (USB HID) simulation is not part of MWatch.
/// </summary>
public sealed class KeySender
{
    public const int PerRuleMs = 1000, PerMinute = 20;
    private readonly Dictionary<string, long> _last = new();
    private readonly Queue<long> _times = new();
    private readonly object _lock = new();
    private readonly List<string> _log = new();

    public bool Enabled { get; set; }
    public HashSet<string> AllowedRules { get; set; } = new(StringComparer.Ordinal);
    public string GameTitle { get; set; } = "MapleStory";
    /// <summary>Raised on the calling thread whenever the log changes.</summary>
    public event Action? Logged;
    public IReadOnlyList<string> Log { get { lock (_lock) return _log.ToArray(); } }

    /// <summary>The decision part, without any Windows call, so it can be tested. Returns null when allowed, else the reason.</summary>
    public static string? Decide(bool enabled, ISet<string> allowed, string rule, string? scanName, bool gameInFront, bool panic, Dictionary<string, long> last, Queue<long> times, long nowMs)
    {
        if (panic) return "panic key was pressed: switch the key sender on again by hand";
        if (!enabled) return "key sending is off in MWatch";
        if (string.IsNullOrEmpty(rule) || !allowed.Contains(rule)) return $"rule \"{rule}\" is not on the allow list";
        if (scanName is null) return "key not allowed";
        if (!gameInFront) return "the game is not the window in front";
        while (times.Count > 0 && nowMs - times.Peek() >= 60_000) times.Dequeue();
        if (last.TryGetValue(rule, out var t) && nowMs - t < PerRuleMs) return "rule cool-down";
        if (times.Count >= PerMinute) return "rate limit (per minute)";
        last[rule] = nowMs; times.Enqueue(nowMs);
        return null;
    }

    private bool _panic;
    /// <summary>The panic key (configurable on the Maple Watch page); the default is Ctrl+Shift+Pause.</summary>
    public string PanicKey { get; set; } = Hotkeys.DefPanic;
    /// <summary>Called by the window's timer: the panic key (PanicKey) switches the sender off at once.</summary>
    public void PollPanic()
    {
        if (!Enabled) return;
        if (Hotkeys.Of(PanicKey, Hotkeys.DefPanic).IsDown()) { _panic = true; Enabled = false; Add("PANIC key: key sending switched off"); PanicStopped?.Invoke(); }
    }
    public event Action? PanicStopped;
    public void ClearPanic() => _panic = false;

    public void Request(string rule, string key)
    {
        var scan = ScanFor(key);
        bool front = GameWindow.Is(Win32.GetForegroundWindow(), GameTitle);
        string? why;
        lock (_lock) why = Decide(Enabled, AllowedRules, rule, scan?.name, front, _panic, _last, _times, Environment.TickCount64);
        if (why is not null) { Add($"refused {key} (rule {rule}): {why}"); return; }
        Add(Press(scan!.Value.code, scan.Value.ext)
            ? $"sent {key} (rule {rule})"
            : $"Windows refused {key} (rule {rule}): if the game runs as administrator, restart MWatch as administrator");
    }

    private void Add(string text)
    {
        lock (_lock) { _log.Insert(0, $"{DateTime.Now:HH:mm:ss}  {text}"); if (_log.Count > 40) _log.RemoveAt(_log.Count - 1); }
        Logged?.Invoke();
    }

    /// <summary>Set-1 scan codes for a US layout. Only keys a game bar uses: letters, digits, F1-F12, modifiers, Space, arrows, Ins/Del/Home/End/PgUp/PgDn.</summary>
    private static readonly Dictionary<string, (ushort code, bool ext)> Codes = Build();
    private static Dictionary<string, (ushort, bool)> Build()
    {
        var d = new Dictionary<string, (ushort, bool)>();
        const string row1 = "QWERTYUIOP", row2 = "ASDFGHJKL", row3 = "ZXCVBNM";
        for (int i = 0; i < row1.Length; i++) d[row1[i].ToString()] = ((ushort)(0x10 + i), false);
        for (int i = 0; i < row2.Length; i++) d[row2[i].ToString()] = ((ushort)(0x1E + i), false);
        for (int i = 0; i < row3.Length; i++) d[row3[i].ToString()] = ((ushort)(0x2C + i), false);
        for (int i = 1; i <= 9; i++) d[i.ToString()] = ((ushort)(0x01 + i), false);
        d["0"] = (0x0B, false);
        for (int i = 1; i <= 10; i++) d["F" + i] = ((ushort)(0x3A + i), false);
        d["F11"] = (0x57, false); d["F12"] = (0x58, false);
        d["Control"] = (0x1D, false); d["Shift"] = (0x2A, false); d["Alt"] = (0x38, false); d["Space"] = (0x39, false); d["Escape"] = (0x01, false);
        d["Insert"] = (0x52, true); d["Delete"] = (0x53, true); d["Home"] = (0x47, true); d["End"] = (0x4F, true); d["PageUp"] = (0x49, true); d["PageDown"] = (0x51, true);
        d["ArrowUp"] = (0x48, true); d["ArrowDown"] = (0x50, true); d["ArrowLeft"] = (0x4B, true); d["ArrowRight"] = (0x4D, true);
        return d;
    }

    /// <summary>The scan code of a canonical key name (the hub already normalises it; this checks again).</summary>
    public static (string name, ushort code, bool ext)? ScanFor(string key)
    {
        var k = key == " " ? "Space" : key.Length == 1 ? key.ToUpperInvariant() : key;
        if (k.StartsWith("f", StringComparison.Ordinal)) k = "F" + k[1..];
        return Codes.TryGetValue(k, out var c) ? (k, c.code, c.ext) : null;
    }

    private static bool Press(ushort code, bool ext)
    {
        uint flags = Win32.KEYEVENTF_SCANCODE | (ext ? Win32.KEYEVENTF_EXTENDEDKEY : 0);
        var inputs = new Win32.INPUT[2];
        inputs[0] = Win32.Key(code, flags);
        inputs[1] = Win32.Key(code, flags | Win32.KEYEVENTF_KEYUP);
        bool down = Win32.SendInput(1, [inputs[0]], Marshal.SizeOf<Win32.INPUT>()) == 1;
        Thread.Sleep(40);   // a real key stays down a moment
        bool up = Win32.SendInput(1, [inputs[1]], Marshal.SizeOf<Win32.INPUT>()) == 1;   // sent even when the press failed: no key stays down
        return down && up;
    }
}
