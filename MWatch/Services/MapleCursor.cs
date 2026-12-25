using System.Runtime.InteropServices;
using System.Text.Json;

namespace MWatch.Services;

/// <summary>
/// The MapleStory cursor inside MWatch, with the same frames, states and animation timing as the web apps
/// (shared/design/cursors/maplestory/frames/cursors.json): point, clickable (hover on buttons), press, pickup (drag),
/// scroll_v / scroll_h, busy. Each frame becomes a Windows cursor; MWatch's own windows answer WM_SETCURSOR with it.
/// </summary>
public sealed partial class MapleCursor : IDisposable
{
    private sealed record Frame(IntPtr Cursor, int Ms);
    private readonly Dictionary<string, Frame[]> _states = [];
    private readonly List<(IntPtr Hwnd, Win32.SubclassProc Proc)> _hooked = [];
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _timer;
    private string _state = "point";
    private int _frame;
    private IntPtr _current;
    private readonly IntPtr _root;
    public bool Enabled { get; set; } = true;

    public MapleCursor(IntPtr rootHwnd, double scale)
    {
        _root = rootHwnd;
        var dir = Path.Combine(AppContext.BaseDirectory, "Assets", "cursor");
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "cursors.json")));
            foreach (var st in doc.RootElement.EnumerateObject())
            {
                var list = new List<Frame>();
                foreach (var f in st.Value.GetProperty("frames").EnumerateArray())
                {
                    var c = Make(Path.Combine(dir, f.GetProperty("src").GetString()!), f.GetProperty("ox").GetInt32(), f.GetProperty("oy").GetInt32(), scale);
                    if (c != IntPtr.Zero) list.Add(new Frame(c, Math.Max(0, f.GetProperty("ms").GetInt32())));
                }
                if (list.Count > 0) _states[st.Name] = [.. list];
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException) { }
        _current = _states.TryGetValue("point", out var p) ? p[0].Cursor : IntPtr.Zero;
        // a UI-thread timer: SetCursor only changes the cursor of the thread that calls it
        _timer = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) => Advance();
        HookAll();
    }

    /// <summary>Sets the state ("point", "clickable", "press", "pickup", "scroll_v", "scroll_h", "busy" ...); unknown states fall back to point.</summary>
    public void Set(string state)
    {
        if (!_states.ContainsKey(state)) state = "point";
        if (state == _state) return;
        _state = state; _frame = 0;
        Show();
    }

    /// <summary>WinUI sets its own arrow while it handles pointer input; call after that to put the current frame back.</summary>
    public void Apply() { if (Enabled && _current != IntPtr.Zero && Over()) SetCursor(_current); }

    private void Show()
    {
        if (!_states.TryGetValue(_state, out var frames)) return;
        var f = frames[_frame % frames.Length];
        _current = f.Cursor;
        if (Enabled && Over()) SetCursor(_current);
        _timer.Stop();
        if (frames.Length > 1 && f.Ms > 0) { _timer.Interval = TimeSpan.FromMilliseconds(f.Ms); _timer.Start(); }
    }
    private void Advance() { _frame++; Show(); }

    private bool Over()
    {
        if (!Win32.GetCursorPos(out var pt)) return false;
        var h = WindowFromPoint(pt);
        while (h != IntPtr.Zero) { if (h == _root) return true; h = GetParent(h); }
        return false;
    }

    /// <summary>WinUI draws into child windows; each one answers WM_SETCURSOR with the current frame. Call again if new child windows appear.</summary>
    public void HookAll()
    {
        Hook(_root);
        EnumChildWindows(_root, (h, _) => { Hook(h); return true; }, IntPtr.Zero);
    }
    private void Hook(IntPtr h)
    {
        if (_hooked.Any(x => x.Hwnd == h)) return;
        Win32.SubclassProc proc = (hWnd, msg, w, l, id, data) =>
        {
            const uint WM_SETCURSOR = 0x20;
            if (msg == WM_SETCURSOR && Enabled && _current != IntPtr.Zero && (l.ToInt64() & 0xFFFF) == 1) { SetCursor(_current); return (IntPtr)1; }
            return Win32.DefSubclassProc(hWnd, msg, w, l);
        };
        if (Win32.SetWindowSubclass(h, proc, (UIntPtr)77, UIntPtr.Zero)) _hooked.Add((h, proc));
    }

    // a PNG frame to a Windows cursor with its hot spot, scaled for the display (nearest neighbour keeps the pixel art sharp)
    private static IntPtr Make(string png, int ox, int oy, double scale)
    {
        try
        {
            using var src = new System.Drawing.Bitmap(png);
            int w = Math.Max(1, (int)Math.Round(src.Width * scale)), h = Math.Max(1, (int)Math.Round(src.Height * scale));
            using var bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(src, 0, 0, w, h);
            }
            IntPtr color = bmp.GetHbitmap(System.Drawing.Color.FromArgb(0, 0, 0, 0));
            IntPtr mask = CreateBitmap(w, h, 1, 1, IntPtr.Zero);
            var info = new ICONINFO { fIcon = false, xHotspot = (int)Math.Round(ox * scale), yHotspot = (int)Math.Round(oy * scale), hbmMask = mask, hbmColor = color };
            var cur = CreateIconIndirect(ref info);
            DeleteObject(color); DeleteObject(mask);
            return cur;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or ExternalException) { return IntPtr.Zero; }
    }

    public void Dispose()
    {
        _timer.Stop();
        foreach (var (h, p) in _hooked) Win32.RemoveWindowSubclass(h, p, (UIntPtr)77);
        foreach (var f in _states.Values.SelectMany(x => x)) DestroyCursor(f.Cursor);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO { [MarshalAs(UnmanagedType.Bool)] public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
    private delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr CreateIconIndirect(ref ICONINFO info);
    [DllImport("user32.dll")] private static extern bool DestroyCursor(IntPtr c);
    [DllImport("user32.dll")] private static extern IntPtr SetCursor(IntPtr c);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Win32.POINT p);
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr h);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bits, IntPtr data);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
}
