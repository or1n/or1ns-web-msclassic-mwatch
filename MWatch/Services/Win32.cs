using System.Runtime.InteropServices;

namespace MWatch.Services;

/// <summary>
/// The Windows functions MWatch uses. None of them read another program's memory or hook it. The only input MWatch sends is the owner's opt-in key press in KeySender (SendInput).
/// Windows are only listed and measured, keys are only received (Raw Input), and the overlay is MWatch's own window.
/// </summary>
internal static partial class Win32
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindowVisible(IntPtr hWnd);
    [LibraryImport("user32.dll")] public static partial uint GetDpiForWindow(IntPtr hWnd);
    /// <summary>Reads whether a key is down right now. Read-only: it sends and changes nothing.</summary>
    [LibraryImport("user32.dll")] public static partial short GetAsyncKeyState(int vKey);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindow(IntPtr hWnd);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsIconic(IntPtr hWnd);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW", StringMarshalling = StringMarshalling.Utf16)] public static partial int GetWindowText(IntPtr hWnd, [Out] char[] buf, int max);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetClientRect(IntPtr hWnd, out RECT r);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool ClientToScreen(IntPtr hWnd, ref POINT p);
    [LibraryImport("user32.dll")] public static partial IntPtr GetForegroundWindow();
    [LibraryImport("user32.dll")] public static partial IntPtr GetWindow(IntPtr hWnd, uint cmd);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static partial IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", StringMarshalling = StringMarshalling.Utf16)] public static partial int GetClassName(IntPtr hWnd, [Out] char[] buf, int max);
    public const uint GW_HWNDPREV = 3, GW_OWNER = 4;
    public const int GWL_EXSTYLE = -20;
    public static bool IsTopmost(IntPtr h) => (GetWindowLongPtr(h, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
    public static string ClassOf(IntPtr h)
    {
        var buf = new char[256];
        int n = GetClassName(h, buf, buf.Length);
        return n > 0 ? new string(buf, 0, n) : "";
    }

    // ---- window events, out of context: Windows posts them to this thread; nothing is loaded into any other program ----
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    public const uint EVENT_SYSTEM_FOREGROUND = 3, EVENT_SYSTEM_MINIMIZEEND = 0x17, EVENT_OBJECT_SHOW = 0x8002, EVENT_OBJECT_LOCATIONCHANGE = 0x800B, WINEVENT_OUTOFCONTEXT = 0;
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool UnhookWinEvent(IntPtr hook);

    // ---- the path of a running program, asked from Windows without opening that program ----
    [StructLayout(LayoutKind.Sequential)] private struct PROCESS_IMAGE { public IntPtr ProcessId; public ushort Length, MaximumLength; public IntPtr Buffer; }
    [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int infoClass, ref PROCESS_IMAGE info, int size, out int returned);
    /// <summary>The image path in device form (\Device\HarddiskVolume3\...\name.exe), or null. No handle to the process is opened.</summary>
    public static string? ImagePathOf(uint pid)
    {
        const int Bytes = 2048;
        var buf = Marshal.AllocHGlobal(Bytes);
        try
        {
            var info = new PROCESS_IMAGE { ProcessId = (IntPtr)pid, MaximumLength = Bytes, Buffer = buf };
            return NtQuerySystemInformation(88 /* SystemProcessIdInformation */, ref info, Marshal.SizeOf<PROCESS_IMAGE>(), out _) == 0 && info.Length > 0
                ? Marshal.PtrToStringUni(info.Buffer, info.Length / 2) : null;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    public static string TitleOf(IntPtr h)
    {
        var buf = new char[256];
        int n = GetWindowText(h, buf, buf.Length);
        return n > 0 ? new string(buf, 0, n) : "";
    }

    /// <summary>Titles of the visible top-level windows, for the game window picker.</summary>
    public static List<string> WindowTitles()
    {
        var list = new List<string>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            var t = TitleOf(h).Trim();
            if (t.Length > 0 && !list.Contains(t)) list.Add(t);
            return true;
        }, IntPtr.Zero);
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    }

    [LibraryImport("user32.dll")] public static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    // ---- key sending (KeySender only): SendInput with scan codes, one press at a time ----
    public const uint KEYEVENTF_EXTENDEDKEY = 0x1, KEYEVENTF_KEYUP = 0x2, KEYEVENTF_SCANCODE = 0x8, INPUT_KEYBOARD = 1;
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort VK, Scan; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Explicit)] public struct INPUTUNION { [FieldOffset(0)] public KEYBDINPUT Ki; [FieldOffset(0)] public long Pad1; [FieldOffset(8)] public long Pad2; [FieldOffset(16)] public long Pad3; [FieldOffset(24)] public long Pad4; }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint Type; public INPUTUNION U; }
    public static INPUT Key(ushort scan, uint flags) => new() { Type = INPUT_KEYBOARD, U = new INPUTUNION { Ki = new KEYBDINPUT { Scan = scan, Flags = flags } } };
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint count, INPUT[] inputs, int size);

    // ---- Raw Input: Windows hands keyboard events to a window that asked for them; nothing is hooked or changed ----
    [StructLayout(LayoutKind.Sequential)] public struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }
    [StructLayout(LayoutKind.Sequential)] public struct RAWINPUTHEADER { public uint Type, Size; public IntPtr Device, WParam; }
    [StructLayout(LayoutKind.Sequential)] public struct RAWKEYBOARD { public ushort MakeCode, Flags, Reserved, VKey; public uint Message, ExtraInformation; }
    public const uint RIDEV_INPUTSINK = 0x100, RIDEV_REMOVE = 0x1, RID_INPUT = 0x10000003, RIM_TYPEKEYBOARD = 1, WM_INPUT = 0x00FF;
    [LibraryImport("user32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] public static partial bool RegisterRawInputDevices([In] RAWINPUTDEVICE[] devices, uint count, uint size);
    [LibraryImport("user32.dll")] public static partial uint GetRawInputData(IntPtr hRawInput, uint command, IntPtr data, ref uint size, uint headerSize);

    // ---- window subclass (to receive WM_INPUT on the app window) ----
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate IntPtr SubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data);
    [DllImport("comctl32.dll")] public static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id, UIntPtr data);
    [DllImport("comctl32.dll")] public static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id);
    [LibraryImport("comctl32.dll")] public static partial IntPtr DefSubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    // ---- the overlay window ----
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WNDCLASSEX { public uint Size, Style; public IntPtr WndProc; public int ClsExtra, WndExtra; public IntPtr Instance, Icon, Cursor, Background; public string? MenuName; public string ClassName; public IntPtr IconSm; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr Hwnd; public uint Message; public IntPtr WParam, LParam; public uint Time; public POINT Pt; }

    public const int WS_POPUP = unchecked((int)0x80000000);
    public const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOPMOST = 0x8;
    public const uint WM_DESTROY = 2, WM_PAINT = 0xF, WM_TIMER = 0x113, WM_APP = 0x8000, WM_CLOSE = 0x10, WM_ERASEBKGND = 0x14;
    public const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    public const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4;
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2;
    public static readonly IntPtr HWND_TOPMOST = new(-1), HWND_NOTOPMOST = new(-2), HWND_TOP = IntPtr.Zero;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassExW(ref WNDCLASSEX wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr CreateWindowExW(int exStyle, string className, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [LibraryImport("user32.dll")] public static partial IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool DestroyWindow(IntPtr hWnd);
    [LibraryImport("user32.dll")] public static partial int GetMessageW(out MSG msg, IntPtr hWnd, uint min, uint max);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool TranslateMessage(ref MSG msg);
    [LibraryImport("user32.dll")] public static partial IntPtr DispatchMessageW(ref MSG msg);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [LibraryImport("user32.dll")] public static partial void PostQuitMessage(int code);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool ShowWindow(IntPtr hWnd, int cmd);
    [LibraryImport("user32.dll")] public static partial UIntPtr SetTimer(IntPtr hWnd, UIntPtr id, uint ms, IntPtr proc);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool KillTimer(IntPtr hWnd, UIntPtr id);
    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)] public static partial IntPtr GetModuleHandle(string? name);

    [LibraryImport("gdi32.dll")] public static partial IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [LibraryImport("gdi32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteObject(IntPtr obj);
    [LibraryImport("gdi32.dll")] public static partial IntPtr CreateCompatibleDC(IntPtr hdc);
    [LibraryImport("gdi32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteDC(IntPtr hdc);

    // ---- tray menu at the pointer ----
    [LibraryImport("user32.dll")] public static partial IntPtr CreatePopupMenu();
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool DestroyMenu(IntPtr m);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool AppendMenuW(IntPtr m, uint flags, UIntPtr id, string? text);
    [LibraryImport("user32.dll")] public static partial int TrackPopupMenuEx(IntPtr m, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetCursorPos(out POINT p);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetForegroundWindow(IntPtr hwnd);
}
