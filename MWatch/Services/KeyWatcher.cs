namespace MWatch.Services;

/// <summary>
/// The Maple Watch start key, received with Raw Input (RIDEV_INPUTSINK): Windows sends MWatch's own window a copy of each keyboard
/// event, also while the game has focus. This is how ordinary programs such as recorders and launchers see hotkeys. Nothing is hooked,
/// blocked, changed or sent; the game receives its keys exactly as before.
/// </summary>
public sealed class KeyWatcher : IDisposable
{
    private readonly IntPtr _hwnd;
    private readonly Win32.SubclassProc _proc;   // kept alive for as long as the subclass is installed
    private bool _registered;
    private readonly HashSet<int> _down = [];

    /// <summary>Virtual-key code to report (0 = none).</summary>
    public int WatchVk { get; set; }

    /// <summary>The watched key went down (not repeats while held).</summary>
    public event Action? Pressed;
    /// <summary>Any key went down; used when you set the key by pressing it.</summary>
    public event Action<int>? AnyKey;

    public KeyWatcher(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _proc = WndProc;
        Win32.SetWindowSubclass(hwnd, _proc, 1, 0);
        var dev = new[] { new Win32.RAWINPUTDEVICE { UsagePage = 0x01, Usage = 0x06, Flags = Win32.RIDEV_INPUTSINK, Target = hwnd } };
        _registered = Win32.RegisterRawInputDevices(dev, 1, (uint)System.Runtime.InteropServices.Marshal.SizeOf<Win32.RAWINPUTDEVICE>());
        // Backup: WinUI can take over the window's Raw Input, and Windows hides keys typed into a game that runs as administrator.
        // So the watched key's state is also read every 30 ms. This only reads whether the key is down; nothing is sent to the game.
        _poll = new Timer(_ => Poll(), null, 30, 30);
    }

    private readonly Timer _poll;
    private bool _polledDown;
    private long _lastPress;
    private void Poll()
    {
        int vk = WatchVk; if (vk == 0) { _polledDown = false; return; }
        bool down = (Win32.GetAsyncKeyState(vk) & 0x8000) != 0;
        if (down && !_polledDown) Fire();
        _polledDown = down;
    }
    // both paths can see the same press; report it once
    private void Fire()
    {
        long now = Environment.TickCount64;
        if (now - Interlocked.Exchange(ref _lastPress, now) < 250) return;
        Pressed?.Invoke();
    }

    public bool Active => _registered;

    private unsafe IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        if (msg == Win32.WM_INPUT)
        {
            uint size = 0, header = (uint)sizeof(Win32.RAWINPUTHEADER);
            Win32.GetRawInputData(lParam, Win32.RID_INPUT, IntPtr.Zero, ref size, header);
            if (size > 0 && size <= 256)
            {
                byte* buf = stackalloc byte[(int)size];
                if (Win32.GetRawInputData(lParam, Win32.RID_INPUT, (IntPtr)buf, ref size, header) == size)
                {
                    var h = (Win32.RAWINPUTHEADER*)buf;
                    if (h->Type == Win32.RIM_TYPEKEYBOARD)
                    {
                        var kb = (Win32.RAWKEYBOARD*)(buf + header);
                        int vk = kb->VKey; bool up = (kb->Flags & 1) != 0;
                        if (up) _down.Remove(vk);
                        else if (_down.Add(vk))
                        {
                            AnyKey?.Invoke(vk);
                            if (vk == WatchVk && vk != 0) Fire();
                        }
                    }
                }
            }
        }
        return Win32.DefSubclassProc(hWnd, msg, wParam, lParam);
    }

    /// <summary>A key name as the web page stores it (KeyboardEvent.key or .code) to a virtual-key code; 0 when unknown.</summary>
    public static int ToVk(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return 0;
        var k = key.Trim();
        if (k.StartsWith("Key", StringComparison.Ordinal) && k.Length == 4) k = k[3..];
        if (k.StartsWith("Digit", StringComparison.Ordinal) && k.Length == 6) k = k[5..];
        if (k.Length == 1)
        {
            char c = char.ToUpperInvariant(k[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9') return c;
            if (c == ' ') return 0x20;
        }
        if (k.Length >= 2 && k[0] == 'F' && int.TryParse(k[1..], out var f) && f is >= 1 and <= 24) return 0x70 + f - 1;
        return k switch
        {
            "Shift" or "ShiftLeft" or "ShiftRight" => 0x10,
            "Control" or "ControlLeft" or "ControlRight" => 0x11,
            "Alt" or "AltLeft" or "AltRight" => 0x12,
            "Space" or "Spacebar" => 0x20,
            "PageUp" => 0x21, "PageDown" => 0x22, "End" => 0x23, "Home" => 0x24,
            "ArrowLeft" => 0x25, "ArrowUp" => 0x26, "ArrowRight" => 0x27, "ArrowDown" => 0x28,
            "Insert" => 0x2D, "Delete" => 0x2E, "Enter" => 0x0D, "Tab" => 0x09,
            _ => 0,
        };
    }

    /// <summary>A virtual-key code back to the name the page uses.</summary>
    public static string ToName(int vk) => vk switch
    {
        >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => "F" + (vk - 0x6F),
        0x10 => "Shift", 0x11 => "Control", 0x12 => "Alt", 0x20 => " ",
        0x21 => "PageUp", 0x22 => "PageDown", 0x23 => "End", 0x24 => "Home",
        0x25 => "ArrowLeft", 0x26 => "ArrowUp", 0x27 => "ArrowRight", 0x28 => "ArrowDown",
        0x2D => "Insert", 0x2E => "Delete", 0x0D => "Enter", 0x09 => "Tab",
        _ => "",
    };

    public void Dispose()
    {
        _poll.Dispose();
        if (_registered)
        {
            var dev = new[] { new Win32.RAWINPUTDEVICE { UsagePage = 0x01, Usage = 0x06, Flags = Win32.RIDEV_REMOVE, Target = IntPtr.Zero } };
            Win32.RegisterRawInputDevices(dev, 1, (uint)System.Runtime.InteropServices.Marshal.SizeOf<Win32.RAWINPUTDEVICE>());
            _registered = false;
        }
        Win32.RemoveWindowSubclass(_hwnd, _proc, 1);
    }
}
