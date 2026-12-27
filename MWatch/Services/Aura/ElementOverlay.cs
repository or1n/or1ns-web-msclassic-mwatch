using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using MWatch.Services;

namespace MWatch.Aura;

/// <summary>
/// The one see-through, click-through window over the game (OVERLAY-SPEC section 7): every element is a layer inside it, drawn back to front in list order.
/// One window = one Z-order, one DPI decision and one redraw loop. A 50 ms timer (20 a second at most) evaluates the triggers on the newest readings;
/// a frame is drawn only when the active set or a reading changed, or an active aura is animated. Only the area around the active auras is pushed.
/// It never takes focus or clicks and does not touch the game.
/// </summary>
public sealed class ElementOverlay : IDisposable
{
    private const uint WM_STOP = Win32.WM_APP + 2;
    private const int TIMER_TICK = 1, TIMER_FOLLOW = 2;
    private readonly Thread _thread;
    private readonly Win32.WndProc _proc;
    private IntPtr _hwnd, _game;
    private GameEvents? _events;
    private bool _visible, _drawn;
    private int _w, _h, _gx, _gy, _lastVer = -1, _lastW;
    private ulong _lastMask;
    private readonly int[] _act = new int[ElementDoc.MaxElements];
    private readonly ElementDraw?[] _pool = new ElementDraw?[ElementDoc.MaxElements];
    private Bitmap? _bmp, _layer;
    private readonly TextValues _vals = new();

    public ElementEngine Engine { get; } = new();
    private readonly HpMpConfig _hpmp = new();
    /// <summary>The hpmp config of the web page: potion picture and key of the HP / MP alert elements; redrawn when it changes.</summary>
    public void SetHpMp(string json)
    {
        _hpmp.Set(json);
        foreach (var k in new[] { "hp", "mp" }) if (HubUrl(_hpmp.Get(k).Icon) is { } u) Icons.Warm([u]);
        lock (Engine.Gate) Engine.Touch();
    }
    private static string? HubUrl(string? src) => src is { Length: > 0 } ? src.StartsWith('/') ? HubClient.Origin + src : src : null;
    public ElementFeed Feed { get; }
    public string GameTitle { get; set; } = "MapleStory";
    public volatile bool Enabled = true;
    public bool GameFound { get; private set; }
    /// <summary>The start key shown for {key} when a buff has none.</summary>
    public string Key { get; set; } = "";

    public ElementOverlay()
    {
        Feed = new ElementFeed(Engine);
        _proc = WndProc;
        _thread = new Thread(Run) { IsBackground = true, Name = "MWatch elements" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public void SetDoc(ElementDoc? doc) { lock (Engine.Gate) Engine.SetDoc(doc); }
    public void SetOff(string id, bool off) { lock (Engine.Gate) Engine.SetOff(id, off); }
    /// <summary>Shows the aura for 6 seconds whatever its trigger says.</summary>
    public void TestFire(string id) { lock (Engine.Gate) Engine.Force(id, Environment.TickCount64, 6000); }
    public void ResetGame() => _game = IntPtr.Zero;
    /// <summary>Vitals panels follow one switch, alerts the other.</summary>
    public void Switches(bool alerts, bool vitals)
    {
        lock (Engine.Gate) { Engine.Shown = e => ElementSwitches.Shown(e, alerts, vitals); Engine.Touch(); }
    }

    private void Run()
    {
        var inst = Win32.GetModuleHandle(null);
        var wc = new Win32.WNDCLASSEX { Size = (uint)Marshal.SizeOf<Win32.WNDCLASSEX>(), WndProc = Marshal.GetFunctionPointerForDelegate(_proc), Instance = inst, ClassName = "MWatchElements" };
        Win32.RegisterClassExW(ref wc);
        _hwnd = Win32.CreateWindowExW(Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE,
            wc.ClassName, "MWatch elements", Win32.WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
        Win32.SetTimer(_hwnd, TIMER_FOLLOW, 500, IntPtr.Zero);
        _events = new GameEvents(_hwnd, () => _game, Follow);
        Win32.SetTimer(_hwnd, TIMER_TICK, 50, IntPtr.Zero);
        while (Win32.GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0) { Win32.TranslateMessage(ref msg); Win32.DispatchMessageW(ref msg); }
    }

    private IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case Win32.WM_TIMER when w == TIMER_FOLLOW: Follow(); return 0;
            case Win32.WM_TIMER when w == TIMER_TICK: try { Tick(); } catch (Exception ex) when (ex is ArgumentException or ExternalException or InvalidOperationException or OutOfMemoryException) { _lastVer = -1; } return 0;
            case WM_STOP: Win32.DestroyWindow(h); return 0;
            case Win32.WM_TIMER when w == GameEvents.SettleTimer: Win32.KillTimer(h, GameEvents.SettleTimer); Follow(); return 0;
            case Win32.WM_DESTROY: _events?.Dispose(); Win32.PostQuitMessage(0); return 0;
        }
        return Win32.DefWindowProcW(h, msg, w, l);
    }

    private void Tick()
    {
        Feed.Expire(Environment.TickCount64);
        // one lock for the document, the evaluation and the frame: a new document cannot change the indexes half way
        lock (Engine.Gate) lock (DrawLock.Gate) Render();
    }

    private void Render()
    {
        var doc = Engine.Doc;
        if (!_visible || !Enabled || doc is null || _w <= 0 || _h <= 0) { if (_drawn) Clear(); _lastVer = -1; return; }
        long now = Environment.TickCount64; int n = Engine.Evaluate(now, _act), ver = Engine.Version;
        ulong mask = 0; bool anim = false;
        for (int k = 0; k < n; k++) { mask |= 1UL << _act[k]; var f = doc.Elements[_act[k]].Fx.Anim; anim |= f.MainKind != "none" || f.StartMs > 0 && f.StartKind != "none" && Engine.ElapsedMs(_act[k], now) < f.StartMs || Engine.FinishAt(_act[k]) is not null; }
        if (n == 0) { if (_drawn) Clear(); _lastMask = 0; _lastVer = ver; return; }
        var clocks = ""; for (int k = 0; k < n; k++) if (doc.Elements[_act[k]].Clock is { } c) clocks += ClockFormat.Text(c, SessionMs()) + "|";
        if (doc.Elements.Any(e => e.Cover is { Fill: "template" })) clocks += StaticDraw.Loaded();
        Capture(doc);
        if (mask == _lastMask && ver == _lastVer && !anim && _w == _lastW && clocks == _lastClocks) return;
        _lastClocks = clocks;
        _lastMask = mask; _lastVer = ver; _lastW = _w;
        Frame(doc, n, now);
    }

    private string _lastClocks = "";
    private bool _excluded;
    private double SessionMs() => Feed.Vitals is { } v ? (v.SessionMs ?? v.ElapsedMs ?? 0) + (v.SessionStateText == "running" ? Environment.TickCount64 - Feed.VitalsAt : 0) : 0;

    /// <summary>With an EXP cover that must not be captured, this window is left out of screen shares, so the reader still sees the EXP.</summary>
    private void Capture(ElementDoc doc)
    {
        bool want = doc.Elements.Any(e => e.On && e.Cover is { ExcludeCapture: true });
        if (want == _excluded) return;
        if (SetWindowDisplayAffinity(_hwnd, want ? 0x11u : 0u)) _excluded = want;
    }
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    private void Frame(ElementDoc doc, int n, long now)
    {
        var vit = Feed.Vitals; var buffs = Feed.Buffs; int on = 0; foreach (var b in buffs) if (b.Cls == "on") on++;
        var placed = ElementLayout.LayoutDocument(doc, _w, _h, Math.Max(1, on)); Rectangle region = Rectangle.Empty;
        var draws = new List<ElementDraw>();
        for (int k = 0; k < n; k++)
        {
            int i = _act[k]; var e = doc.Elements[i]; if (!placed.TryGetValue(e.Id, out var first)) continue;
            if (e.Cover is { } cover)
            {
                var rects = CoverGeometry.Rects(cover, _w, _h); if (rects.Count == 0) continue;
                double x0 = rects.Min(q => q.X), y0 = rects.Min(q => q.Y);
                first = new PlacedElement([x0, y0, rects.Max(q => q.X + q.W) - x0, rects.Max(q => q.Y + q.H) - y0], new Dictionary<string, double[]>());
            }
            var ended = Ended(e, i, buffs);
            for (int j = 0; j < Math.Max(1, ended.Count); j++)
            {
            ElementDraw d;
            if (j == 0) d = _pool[i] ??= new ElementDraw();
            else if (!_more.TryGetValue(i * 64 + j, out d!)) _more[i * 64 + j] = d = new ElementDraw();
            var pl = j == 0 ? first : Shift(first, AlertStack.OffsetY(first.Box[1], first.Box[3], j, _h));
            d.El = e; d.Placed = pl; d.Alone = placed.TryGetValue(e.Id + "-buffs", out var al) ? al.Box : null; d.Vitals = vit; d.AreaH = _h; d.AreaW = _w;
            double t = Engine.ElapsedMs(i, now); double iconH = pl.Parts.TryGetValue("icon", out var ib) ? ib[3] : pl.Box[3];
            d.Anim = ElementAnim.At(e.Fx.Anim, t, Engine.FinishAt(i), iconH);
            Fill(d, e, vit, buffs, now, j < ended.Count ? ended[j] : null); d.ClockText = e.Clock is { } ck ? ClockFormat.Text(ck, SessionMs()) : ""; d.Plan = e.IsPanel ? PanelPlan.Make(d) : null;
            var r = ElementRender.Region(d, _w, _h); region = region.IsEmpty ? r : Rectangle.Union(region, r);
            draws.Add(d);
            }
        }
        if (region.Width < 1 || region.Height < 1) { if (_drawn) Clear(); return; }
        if (_bmp is null || _bmp.Width != region.Width || _bmp.Height != region.Height) { _bmp?.Dispose(); _layer?.Dispose(); _bmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppPArgb); _layer = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppPArgb); }
        using (var g = Graphics.FromImage(_bmp))
        {
            g.Clear(Color.Transparent); g.TranslateTransform(-region.X, -region.Y);
            foreach (var d in draws) ElementRender.Draw(g, d, _layer!, region);
        }
        Push(_bmp, region); _drawn = true;
    }

    private readonly Dictionary<int, ElementDraw> _more = [];   // the second and later alerts of one "any buff" box

    /// <summary>The buffs an "any buff" alert box shows now, each as its own alert.</summary>
    private List<BuffInfo> Ended(Element e, int i, BuffInfo[] list)
    {
        if (!e.IsAlert || e.Trigger is not { BuffId: < 0 } t || t.Source is "hp" or "mp" or "exp") return [];
        long seen = Engine.SeenBuffs(i);
        return [.. list.Where(b => AlertStack.IsLost(seen, b.I, b.Cls == "on", b.Status, t.Secs, SecsLeftOrNaN(b))).Take(8)];
    }

    private static PlacedElement Shift(PlacedElement p, double dy)
    {
        double[] Move(double[] a) { var c = (double[])a.Clone(); c[1] += dy; return c; }
        return new PlacedElement(Move(p.Box), p.Parts.ToDictionary(x => x.Key, x => Move(x.Value)));
    }

    private static string Num(double? v) => v is { } x ? x.ToString("N0", CultureInfo.InvariantCulture) : "--";
    private static string Clock(double? ms) { if (ms is not { } m || m < 0) return "--"; var s = (long)(m / 1000); return $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}"; }

    /// <summary>Resolves the buff, key, icon, text, info rows and buffs row of one element (strings are rebuilt here; one frame at most 20 times a second).</summary>
    private void Fill(ElementDraw d, Element e, VitalsReading? vit, BuffInfo[] list, long now, BuffInfo? own = null)
    {
        var map = Engine.R.Map; BuffInfo? buff = null; int want = e.Trigger?.BuffId ?? -1;
        if (e.IsAlert)
        {
            if (own is not null) buff = own;
            else if (want >= 0) { foreach (var b in list) if (b.I == want) { buff = b; break; } }
            else { int lost = Feed.LastLost; foreach (var b in list) if (b.I == lost) { buff = b; break; } buff ??= list.FirstOrDefault(); }
        }
        d.Key = buff?.Hotkey is { Length: > 0 } hk ? (hk == " " ? "Space" : hk) : Key;
        if (buff is null && d.Key.Length == 0) d.Key = "F";
        d.Icon = buff?.Icon is { Length: > 0 } ic ? Icons.Cached(ic, out _) : null;
        if (buff?.Icon is { Length: > 0 } ic2 && d.Icon is null) Icons.Warm([ic2]);
        var potion = e.IsAlert ? _hpmp.LookFor(e.Trigger?.Source) : null;
        if (potion is not null)
        {
            // an HP / MP alert shows the chosen potion and its key, never a buff's; no key chosen = no key drawn
            d.Key = potion.Key ?? "";
            d.Icon = HubUrl(potion.Icon) is { } pu ? Icons.Cached(pu, out _) : null;
            if (d.Icon is null && HubUrl(potion.Icon) is { } pw) Icons.Warm([pw]);
        }
        var v = _vals; v.Buff = potion?.Text ?? buff?.Name ?? "Haste"; v.Key = d.Key;
        v.Hp = vit?.Hp is { } h ? $"{h.Pct.ToString("0", CultureInfo.InvariantCulture)}%" : "--";
        v.Mp = vit?.Mp is { } m ? $"{m.Pct.ToString("0", CultureInfo.InvariantCulture)}%" : "--";
        v.Exp = vit?.ExpPct is { } x ? x.ToString("0.##", CultureInfo.InvariantCulture) + "%" : "--";
        v.PerHour = Num(vit?.PerHour); v.Eta = ElementRenderText.Eta(vit?.EtaMs); v.Map = map ?? "--";
        d.Vals = v;
        if (e.IsAlert || e.IsStatic) return;
        var rows = new List<(string, string)>();
        foreach (var r in (e.Show!.Details ? e.Details! : []).Concat(e.Show.Map ? ["map"] : []))
            rows.Add(r switch
            {
                "perhour" => ("EXP / hour", Num(vit?.PerHour)), "gained" => ("Gained", Num(vit?.Gained)), "levelups" => ("Level-ups", vit?.LevelUps is { } lu ? lu.ToString("0.##", CultureInfo.InvariantCulture) : "--"),
                "ttl" => ("Time to level", ElementRenderText.Eta(vit?.EtaMs)), "left" => ("Left in level", Num(vit?.Remaining)),
                "session" => ("Session time", Clock(vit?.SessionMs ?? vit?.ElapsedMs) + (vit?.SessionStateText == "paused" ? " (paused)" : "")), _ => ("Map", string.IsNullOrWhiteSpace(map) ? "-" : map),
            });
        d.Rows = [.. rows]; d.Buffs.Clear();
        if (e.Show!.Buffs)
            // left to right as the icons sit in the game
            foreach (var b in list.Where(x => x.Cls == "on").OrderBy(x => x.Slot ?? double.MaxValue)) d.Buffs.Add((Picture(b.Icon), SecsLeftOrNaN(b), b.Item, b.Duration));
    }
    /// <summary>A buff picture once it has arrived; asked for when MWatch does not have it yet.</summary>
    private static System.Drawing.Image? Picture(string? src)
    {
        if (src is not { Length: > 0 }) return null; var img = Icons.Cached(src, out var known); if (!known) Icons.Warm([src]); return img;
    }
    private double SecsLeftOrNaN(BuffInfo b) => ElementFeed.SecsLeft(b, Environment.TickCount64 - Feed.ReceivedAt);

    private void Clear()
    {
        using var bmp = new Bitmap(1, 1, PixelFormat.Format32bppPArgb);
        Push(bmp, new Rectangle(0, 0, 1, 1)); _drawn = false;
    }

    private void Push(Bitmap bmp, Rectangle at)
    {
        var screen = GetDC(IntPtr.Zero); var mem = Win32.CreateCompatibleDC(screen);
        var hb = bmp.GetHbitmap(Color.FromArgb(0)); var old = Win32.SelectObject(mem, hb);
        try
        {
            var size = new SIZE { cx = at.Width, cy = at.Height }; var src = new Win32.POINT(); var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            var dst = new Win32.POINT { X = _gx + at.X, Y = _gy + at.Y };
            UpdateLayeredWindow(_hwnd, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);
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
        if (!GameFound || !Enabled || !Win32.GetClientRect(_game, out var rc) || rc.Right <= 0 || rc.Bottom <= 0)
        {
            if (_visible) { Win32.ShowWindow(_hwnd, Win32.SW_HIDE); _visible = false; _drawn = false; }
            return;
        }
        var p = new Win32.POINT(); Win32.ClientToScreen(_game, ref p);
        if (_w != rc.Right || _h != rc.Bottom || _gx != p.X || _gy != p.Y) _lastVer = -1;   // the window moved or was resized: draw again
        _w = rc.Right; _h = rc.Bottom; _gx = p.X; _gy = p.Y;
        OverlayZ.Place(_hwnd, _game);
        _visible = true;
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero) Win32.PostMessageW(_hwnd, WM_STOP, 0, 0);
        _thread.Join(1000); _bmp?.Dispose(); _layer?.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref Win32.POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref Win32.POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
}
