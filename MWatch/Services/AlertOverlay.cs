using System.Runtime.InteropServices;

namespace MWatch.Services;

/// <summary>
/// MWatch's own see-through, click-through window laid over the game's client area, on its own thread. It draws the alert with
/// per-pixel transparency (smooth outlines and glows), using AlertRender, the same steps as the Alert design tab's preview.
/// It never takes focus, never receives clicks and does not touch the game.
/// </summary>
public sealed class AlertOverlay : IDisposable
{
    private const uint WM_SHOW = Win32.WM_APP + 1, WM_STOP = Win32.WM_APP + 2, WM_LIVE = Win32.WM_APP + 3, WM_SHOW_END = Win32.WM_APP + 4, WM_PAUSE = Win32.WM_APP + 5;
    private const int TIMER_FRAME = 1, TIMER_FOLLOW = 2;

    private readonly Thread _thread;
    private readonly Win32.WndProc _proc;
    private IntPtr _hwnd, _game;
    private GameEvents? _events;
    private volatile string _buff = "";
    private volatile OverlayDesign _design = new();
    private volatile OverlayDesign? _liveDesign;
    private volatile string _liveBuff = "Haste", _liveKey = "";
    private long _shownAt, _liveSince;
    private bool _visible, _cleared = true;
    private int _w, _h, _gx, _gy;

    public string GameTitle { get; set; } = "MapleStory";
    public bool Enabled { get; set; } = true;
    public bool GameFound { get; private set; }
    /// <summary>The start key shown for {key}.</summary>
    public string Key { get; set; } = "";

    public AlertOverlay()
    {
        _proc = WndProc;
        _thread = new Thread(Run) { IsBackground = true, Name = "MWatch overlay" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    private volatile bool _paused;
    /// <summary>Training session paused: a small PAUSED badge stays on the game window whenever no alert is showing.</summary>
    public bool Paused { get => _paused; set { if (_paused == value) return; _paused = value; if (_hwnd != IntPtr.Zero) Win32.PostMessageW(_hwnd, WM_PAUSE, 0, 0); } }

    public void SetDesign(OverlayDesign? d) { if (d is not null) _design = d.Upgraded(); }
    /// <summary>The HP and MP alerts have their own saved layout (same shape, same renderer); until one is saved they use the buff layout.</summary>

    /// <summary>Shows an alert. The page sends "Recast Haste"; the buff name goes into {buff}.</summary>
    public void Show(string text, string? buff = null, string? icon = null, string? key = null, bool hold = false)
    {
        // alerts are shown on worker threads and the picture may take a while to download: everything of one alert is set
        // together, and an older alert that finishes later never overwrites a newer one (it put one buff's picture on another)
        var seq = Interlocked.Increment(ref _showSeq);
        // the alert goes up at once; a picture not downloaded yet is fetched beside it and drawn when it arrives (no waiting on the network)
        var img = Icons.Cached(icon, out var known);
        lock (_showLock)
        {
            if (seq < _showDone) return;
            _showDone = seq;
            _hold = hold;
            _alertKey = string.IsNullOrEmpty(key) ? null : key == " " ? "Space" : key;   // this alert's own key (the buff's hotkey); a later page update cannot change it
            _buff = !string.IsNullOrEmpty(buff) ? buff : text.StartsWith("Recast ", StringComparison.Ordinal) ? text[7..] : text;
            _icon = img;
        }
        // started after the number is taken, so a picture that arrives at once is not dropped
        if (!known) _ = Task.Run(() => { var got = Icons.Get(icon); lock (_showLock) if (_showDone == seq) _icon = got; });
        if (_hwnd != IntPtr.Zero) Win32.PostMessageW(_hwnd, WM_SHOW, 0, 0);
    }
    private volatile System.Drawing.Image? _icon, _liveIcon;
    private long _showSeq, _showDone, _liveSeq, _liveDone;
    private readonly object _showLock = new(), _liveLock = new();
    private volatile bool _hold;
    private volatile string? _alertKey;

    /// <summary>The buff is up again: a held alert for it (or any, when no name) goes away.</summary>
    public void Hide(string? buff)
    {
        if (!string.IsNullOrEmpty(buff) && buff != _buff) return;
        _hold = false; _shownAt = 0;
        if (_hwnd != IntPtr.Zero) Win32.PostMessageW(_hwnd, WM_SHOW_END, 0, 0);
    }

    /// <summary>Live preview from the Alert design tab: drawn until it is turned off.</summary>
    public void Live(LivePreview p)
    {
        var seq = Interlocked.Increment(ref _liveSeq);
        var img = Icons.Cached(p.Icon, out var known);
        lock (_liveLock)
        {
            if (seq < _liveDone) return;
            _liveDone = seq;
            _liveDesign = p.On && p.Design is not null ? p.Design.Upgraded() : null;
            if (!string.IsNullOrEmpty(p.Buff)) _liveBuff = p.Buff;
            if (!string.IsNullOrEmpty(p.Key)) _liveKey = p.Key;
            _liveIcon = img;
        }
        if (!known) _ = Task.Run(() => { var got = Icons.Get(p.Icon); lock (_liveLock) if (_liveDone == seq) _liveIcon = got; if (_hwnd != IntPtr.Zero) Win32.PostMessageW(_hwnd, WM_LIVE, 0, 0); });
        if (_hwnd != IntPtr.Zero) Win32.PostMessageW(_hwnd, WM_LIVE, 0, 0);
    }

    private void Run()
    {
        var inst = Win32.GetModuleHandle(null);
        var wc = new Win32.WNDCLASSEX { Size = (uint)Marshal.SizeOf<Win32.WNDCLASSEX>(), WndProc = Marshal.GetFunctionPointerForDelegate(_proc), Instance = inst, ClassName = "MWatchOverlay2" };
        Win32.RegisterClassExW(ref wc);
        _hwnd = Win32.CreateWindowExW(
            Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE,
            wc.ClassName, "MWatch overlay", Win32.WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
        Win32.SetTimer(_hwnd, TIMER_FOLLOW, 500, IntPtr.Zero);
        _events = new GameEvents(_hwnd, () => _game, Follow);
        while (Win32.GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0) { Win32.TranslateMessage(ref msg); Win32.DispatchMessageW(ref msg); }
    }

    private IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        // an exception leaving a window procedure ends the process: a failed frame is skipped and drawn again
        try { return Handle(h, msg, w, l); }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or InvalidOperationException or OutOfMemoryException) { return 0; }
    }

    private IntPtr Handle(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case WM_SHOW:
                _shownAt = Environment.TickCount64; Follow(); Win32.SetTimer(h, TIMER_FRAME, 33, IntPtr.Zero); return 0;
            case WM_LIVE:
                if (_liveDesign is not null && _liveSince == 0) _liveSince = Environment.TickCount64;
                if (_liveDesign is null) _liveSince = 0;
                Follow(); Win32.SetTimer(h, TIMER_FRAME, 33, IntPtr.Zero); return 0;
            case Win32.WM_TIMER when w == TIMER_FOLLOW:
                Follow(); if (_paused && _liveDesign is null && _shownAt == 0) DrawBadge(); return 0;
            case Win32.WM_TIMER when w == GameEvents.SettleTimer:
                Win32.KillTimer(h, GameEvents.SettleTimer); Follow(); if (_paused && _liveDesign is null && _shownAt == 0) DrawBadge(); return 0;
            case WM_PAUSE:
                Follow(); if (_liveDesign is null && _shownAt == 0) IdleDraw(); return 0;
            case Win32.WM_TIMER when w == TIMER_FRAME:
                if (!Frame()) Win32.KillTimer(h, TIMER_FRAME);
                return 0;
            case WM_SHOW_END:
                Win32.SetTimer(h, TIMER_FRAME, 33, IntPtr.Zero); return 0;
            case WM_STOP: Win32.DestroyWindow(h); return 0;
            case Win32.WM_DESTROY: _events?.Dispose(); Win32.PostQuitMessage(0); return 0;
        }
        return Win32.DefWindowProcW(h, msg, w, l);
    }

    /// <summary>Draws one frame; false when there is nothing more to show.</summary>
    private bool Frame() { lock (DrawLock.Gate) return DrawFrame(); }

    private bool DrawFrame()
    {
        var live = _liveDesign;
        double t; OverlayDesign d; string buff, key; System.Drawing.Image? icon;
        if (live is not null) { d = live; t = (Environment.TickCount64 - _liveSince) / 1000.0; buff = _liveBuff; key = _liveKey; icon = _liveIcon; }
        else if (_shownAt != 0 && ((t = (Environment.TickCount64 - _shownAt) / 1000.0) <= Math.Max(1, _design.Show) || _hold)) { d = _design; buff = _buff; key = _alertKey ?? Key; icon = _icon; }
        else { _shownAt = 0; IdleDraw(); return false; }
        if (!_visible || _w <= 0 || _h <= 0) return true;
        // only the part of the game window around the text is drawn and sent each frame: smooth animation even at 4K
        var r = Region(d, buff, key, icon);
        using var bmp = new System.Drawing.Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        float alpha;
        using (var g = System.Drawing.Graphics.FromImage(bmp)) { g.Clear(System.Drawing.Color.Transparent); g.TranslateTransform(-r.X, -r.Y); alpha = AlertRender.Draw(g, _w, _h, d, buff, key, t, icon); }
        Push(bmp, (byte)Math.Round(alpha * 255), r);
        _cleared = false;
        return true;
    }

    private void IdleDraw() { if (_paused) DrawBadge(); else Clear(); }

    /// <summary>Small PAUSED badge in the top-right corner of the game window, whole-number scale.</summary>
    private void DrawBadge() { lock (DrawLock.Gate) Badge(); }

    private void Badge()
    {
        if (!_visible || _w <= 0 || _h <= 0) return;
        int s = Math.Max(1, (int)Math.Round(_h / 1080.0));
        int bw = 86 * s, bh = 22 * s;
        using var bmp = new System.Drawing.Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.Clear(System.Drawing.Color.Transparent);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var b = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(200, 20, 20, 20))) g.FillRectangle(b, 0, 0, bw, bh);
            using (var p = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, 255, 190, 40), s)) g.DrawRectangle(p, 0, 0, bw - s, bh - s);
            using var f = new System.Drawing.Font("Tahoma", 12 * s, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Pixel);
            using var fmt = new System.Drawing.StringFormat { Alignment = System.Drawing.StringAlignment.Center, LineAlignment = System.Drawing.StringAlignment.Center };
            g.DrawString("PAUSED", f, System.Drawing.Brushes.Gold, new System.Drawing.RectangleF(0, 0, bw, bh), fmt);
        }
        Push(bmp, 255, new System.Drawing.Rectangle(Math.Max(0, _w - bw - 12 * s), 12 * s, bw, bh));
        _cleared = false;
    }

    private void Clear()
    {
        if (_cleared || _w <= 0 || _h <= 0) return;
        using var bmp = new System.Drawing.Bitmap(1, 1, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        Push(bmp, 0, new System.Drawing.Rectangle(0, 0, 1, 1)); _cleared = true;
    }

    // the text's area plus room for the animation (pulse, bob, shake) and the widest effect (glow)
    private (OverlayDesign, string, string, int, int, bool)? _regionKey;
    private System.Drawing.Rectangle _region;
    private System.Drawing.Rectangle Region(OverlayDesign d, string buff, string key, System.Drawing.Image? icon)
    {
        var k = (d, buff, key, _w, _h, icon is not null);
        if (_regionKey == k) return _region;
        using var probe = new System.Drawing.Bitmap(1, 1);
        using var g = System.Drawing.Graphics.FromImage(probe);
        AlertRender.Draw(g, _w, _h, d with { Anim = "none" }, buff, key, 0, icon, out var a);
        float em = _w * d.Size / 100f, pad = em * 0.6f + Math.Max(0, d.EffectW) * _h / 1080f * 14 + 4;
        var rf = System.Drawing.RectangleF.Inflate(a, a.Width * 0.08f + pad, a.Height * 0.08f + pad);
        var r = System.Drawing.Rectangle.Intersect(System.Drawing.Rectangle.Round(rf), new System.Drawing.Rectangle(0, 0, _w, _h));
        if (r.Width < 1 || r.Height < 1) r = new System.Drawing.Rectangle(0, 0, 1, 1);
        _regionKey = k; _region = r;
        return r;
    }

    // per-pixel alpha: the bitmap's own transparency, times one opacity for the whole alert
    private void Push(System.Drawing.Bitmap bmp, byte opacity, System.Drawing.Rectangle at)
    {
        var screen = GetDC(IntPtr.Zero); var mem = Win32.CreateCompatibleDC(screen);
        var hb = bmp.GetHbitmap(System.Drawing.Color.FromArgb(0)); var old = Win32.SelectObject(mem, hb);
        try
        {
            var size = new SIZE { cx = at.Width, cy = at.Height }; var src = new Win32.POINT(); var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = opacity, AlphaFormat = 1 };
            var dst = new Win32.POINT { X = _gx + at.X, Y = _gy + at.Y };
            UpdateLayeredWindow(_hwnd, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2 /* ULW_ALPHA */);
        }
        finally { Win32.SelectObject(mem, old); Win32.DeleteObject(hb); Win32.DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen); }
    }

    /// <summary>Sits exactly on the game's client area, or hides when the game is closed, minimised or the overlay is off.</summary>
    private void Follow()
    {
        Place();
        _events?.Watch();
    }

    private void Place()
    {
        if (_game == IntPtr.Zero || !Win32.IsWindow(_game) || Win32.IsIconic(_game) || !GameWindow.Is(_game, GameTitle)) _game = GameWindow.Find(GameTitle);
        GameFound = _game != IntPtr.Zero;
        bool on = Enabled || _liveDesign is not null;
        if (!GameFound || !on || !Win32.GetClientRect(_game, out var rc) || rc.Right <= 0 || rc.Bottom <= 0)
        {
            if (_visible) { Win32.ShowWindow(_hwnd, Win32.SW_HIDE); _visible = false; }
            return;
        }
        var p = new Win32.POINT();
        Win32.ClientToScreen(_game, ref p);
        if (_w != rc.Right || _h != rc.Bottom) _regionKey = null;
        _w = rc.Right; _h = rc.Bottom; _gx = p.X; _gy = p.Y;
        // the window itself is placed by UpdateLayeredWindow around the text; here it is only kept on top and shown
        OverlayZ.Place(_hwnd, _game);
        _visible = true;
    }

    /// <summary>The game window found last, or zero.</summary>
    public IntPtr Game => GameFound ? _game : IntPtr.Zero;

    /// <summary>Forget the window found so far (after the title changed).</summary>
    public void ResetGame() => _game = IntPtr.Zero;

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero) Win32.PostMessageW(_hwnd, WM_STOP, 0, 0);
        _thread.Join(1000);
    }

    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref Win32.POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref Win32.POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
}

/// <summary>Buff pictures for {icon}: from a data: URL (recorded icon) or the icon address (downloaded once, kept in memory).</summary>
internal static class Icons
{
    private static readonly Dictionary<string, System.Drawing.Image?> Cache = [];
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MWatch", "icons");
    private static readonly RetryGate Retry = new(30_000);
    private static int _loaded;
    /// <summary>Goes up with every picture that arrives.</summary>
    public static int Version => Volatile.Read(ref _loaded);
    /// <summary>The only addresses a picture is loaded from: the local hub (a web address goes through its /api/icon).</summary>
    public static string? Full(string? src) => IconUrl.Resolve(src, HubClient.Origin);
    /// <summary>The picture if it was downloaded before (known = true), without waiting. A failed one counts as known for a short while.</summary>
    public static System.Drawing.Image? Cached(string? src, out bool known)
    {
        known = true; if (Full(src) is not { } url) return null;
        if (url.StartsWith("data:", StringComparison.Ordinal)) return Get(url);
        lock (Cache) if (Cache.TryGetValue(url, out var hit)) return hit;
        known = Retry.Waiting(url, Environment.TickCount64); return null;
    }
    /// <summary>
    /// Every buff and skill picture of the hub's game extract goes into MWatch's own icon folder (each only once): skill icons, item
    /// icons (with and without the shadow), the slot, the shade steps and the digit pictures, so nothing is missing when a buff starts.
    /// </summary>
    public static async Task WarmGamePicturesAsync()
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(await Http.GetStringAsync(HubClient.Origin + "/api/buffs/catalog").ConfigureAwait(false));
            var all = GamePictures(doc.RootElement);
            await Task.Run(() => { foreach (var p in all) Get(p); }).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { }
    }
    /// <summary>The picture paths named by the buff catalog, plus the digits drawn on buffs.</summary>
    internal static List<string> GamePictures(System.Text.Json.JsonElement catalog)
    {
        var all = new List<string>(); var assets = catalog.GetProperty("assets");
        void Add(System.Text.Json.JsonElement e) { if (e.ValueKind == System.Text.Json.JsonValueKind.String && e.GetString() is { Length: > 0 } p) all.Add(p); }
        Add(assets.GetProperty("plate")); foreach (var shade in assets.GetProperty("shades").EnumerateArray()) Add(shade);
        foreach (var kind in new[] { "skills", "items" })
            foreach (var entry in catalog.GetProperty(kind).EnumerateArray())
            {
                if (entry.TryGetProperty("icon", out var icon)) Add(icon);
                if (kind == "items" && entry.TryGetProperty("id", out var id)) all.Add($"/data/sprites/items/iconRaw/{id.GetInt64()}.png");
            }
        for (int d = 0; d < 10; d++) all.Add($"/data/sprites/ui/Basic/ItemNo/{d}.png");
        all.Add("/data/sprites/hud/fonts/cooldown-large.png");
        return all;
    }
    public static void Warm(IEnumerable<string?> srcs) { foreach (var s in srcs) if (!string.IsNullOrEmpty(s)) _ = Task.Run(() => Get(s)); }
    public static System.Drawing.Image? Get(string? src)
    {
        if (Full(src) is not { } url) return null;
        lock (Cache) if (Cache.TryGetValue(url, out var hit)) return hit;
        if (Retry.Waiting(url, Environment.TickCount64)) return null;
        bool data = url.StartsWith("data:", StringComparison.Ordinal);
        // MWatch keeps every buff picture in its own folder (%LOCALAPPDATA%\MWatch\icons): downloaded once, then read from disk
        var file = data ? null : Path.Combine(Dir, Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(url)))[..16] + ".png");
        System.Drawing.Image? img = null;
        try
        {
            byte[] bytes; bool fresh = false;
            if (data) bytes = Convert.FromBase64String(url[(url.IndexOf(',') + 1)..]);
            else if (File.Exists(file)) bytes = File.ReadAllBytes(file);
            else { bytes = Http.GetByteArrayAsync(new Uri(url)).GetAwaiter().GetResult(); fresh = true; }
            try { using var ms = new MemoryStream(bytes); using var tmp = System.Drawing.Image.FromStream(ms); img = new System.Drawing.Bitmap(tmp); }
            catch (ArgumentException) when (file is not null) { File.Delete(file); throw; }   // a broken copy on disk is fetched again
            if (fresh) try { Directory.CreateDirectory(Dir); SafeFile.Write(file!, bytes); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception ex) when (ex is FormatException or HttpRequestException or TaskCanceledException or ArgumentException or IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.ExternalException) { }
        if (img is null && !data) { Retry.Failed(url, Environment.TickCount64); return null; }   // a failure is tried again later, not kept
        lock (Cache) Cache[url] = img;
        Retry.Succeeded(url); Interlocked.Increment(ref _loaded);
        return img;
    }
}
