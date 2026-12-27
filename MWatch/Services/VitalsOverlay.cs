using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace MWatch.Services;
/// <summary>
/// HP, MP and EXP drawn over the game: MWatch's own see-through, click-through window on its own thread, the same kind as the alert.
/// The numbers come from the Vitals web page through the local hub (MWatch reads nothing from the game); where each part goes, what shows and the look
/// come from the overlay design saved on the Vitals page (the hub lays it out for this window's size). It shows only while the page is sharing the game window.
/// </summary>
public sealed class VitalsOverlay : IDisposable
{
    private const int TIMER_POLL = 1, TIMER_FOLLOW = 2;
    private static readonly HttpClient Http = new() { BaseAddress = HubClient.Base, Timeout = TimeSpan.FromSeconds(2) };
    private volatile bool _connected;
    private long _buffsAt;

    private readonly Thread _thread;
    private readonly Win32.WndProc _proc;
    private IntPtr _hwnd, _game;
    private GameEvents? _events;
    private volatile VitalsReading? _reading;
    private volatile HudDesign? _design;
    private readonly Aura.VitalsHold _hold = new();
    private string _drawn = "";
    private bool _visible, _cleared = true, _polling, _fetchingDesign;
    private int _w, _h, _gx, _gy, _tick;
    private long _designAt, _pushedAt;
    // the running buffs (from Maple Watch's page, through the hub) and their pictures
    private sealed record BuffTile(string Name, bool Low, string Left, string Icon);
    private volatile List<BuffTile> _buffs = [];
    private bool _pollingBuffs;

    public string GameTitle { get; set; } = "MapleStory";
    public bool Enabled { get; set; } = true;
    public bool Showing { get; private set; }

    public VitalsOverlay()
    {
        _proc = WndProc;
        _thread = new Thread(Run) { IsBackground = true, Name = "MWatch vitals overlay" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        GameFonts.Load(); GaugeSprites.Load();
    }

    private void Run()
    {
        var inst = Win32.GetModuleHandle(null);
        var wc = new Win32.WNDCLASSEX { Size = (uint)Marshal.SizeOf<Win32.WNDCLASSEX>(), WndProc = Marshal.GetFunctionPointerForDelegate(_proc), Instance = inst, ClassName = "MWatchVitalsOverlay" };
        Win32.RegisterClassExW(ref wc);
        _hwnd = Win32.CreateWindowExW(Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE,
            wc.ClassName, "MWatch vitals", Win32.WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
        Win32.SetTimer(_hwnd, TIMER_POLL, 100, IntPtr.Zero);   // ten times a second, like the page that reads the game
        Win32.SetTimer(_hwnd, TIMER_FOLLOW, 500, IntPtr.Zero);
        _events = new GameEvents(_hwnd, () => _game, Follow);
        while (Win32.GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0) { Win32.TranslateMessage(ref msg); Win32.DispatchMessageW(ref msg); }
    }

    private IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        try { return Handle(h, msg, w, l); }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or InvalidOperationException or OutOfMemoryException) { _drawn = ""; return 0; }
    }

    private IntPtr Handle(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case Win32.WM_TIMER when w == TIMER_POLL: Poll(); Frame(); return 0;
            case Win32.WM_TIMER when w == TIMER_FOLLOW: Follow(); Frame(); return 0;
            case Win32.WM_APP + 3: Frame(); return 0;
            case Win32.WM_APP + 2: Win32.DestroyWindow(h); return 0;
            case Win32.WM_TIMER when w == GameEvents.SettleTimer: Win32.KillTimer(h, GameEvents.SettleTimer); Follow(); return 0;
            case Win32.WM_DESTROY: _events?.Dispose(); Win32.PostQuitMessage(0); return 0;
        }
        return Win32.DefWindowProcW(h, msg, w, l);
    }

    // the requests run on the thread pool; the window thread is never blocked by the network
    private void Poll()
    {
        if (!Enabled) return;
        GameFonts.Load(); GaugeSprites.Load();   // returns at once when loaded or lately failed
        if (!_visible) return;
        // the hub pushes readings and buffs over the event stream; they are only asked for while that stream is down
        if (!_connected && !_polling)
        {
            _polling = true;
            _ = Task.Run(async () =>
            {
                try { _reading = Held(VitalsReading.Parse(await Http.GetStringAsync("api/vitals/state").ConfigureAwait(false))); _pushedAt = Environment.TickCount64; }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { _reading = null; }
                finally { _polling = false; }
            });
        }
        if (!_connected && !_pollingBuffs)
        {
            _pollingBuffs = true;
            _ = Task.Run(async () =>
            {
                try
                {
                    if (JsonSerializer.Deserialize(await Http.GetStringAsync("api/mwatch/state").ConfigureAwait(false), Json.Default.PageState) is { } s && DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - s.At < 8000) OnState(s);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { _buffs = []; }
                finally { _pollingBuffs = false; }
            });
        }
        // the design: at once when the window's size is not what it was laid out for, else every 2 seconds (a change on the Vitals page shows up by itself)
        var d = _design; bool stale = d is null || d.W != _w || d.H != _h || Environment.TickCount64 - _designAt > 2000;
        if (_w > 0 && stale && !_fetchingDesign)
        {
            _fetchingDesign = true; int w = _w, h = _h;
            _ = Task.Run(async () =>
            {
                try { var got = HudDesign.Parse(await Http.GetStringAsync($"api/vitals/layout?w={w}&h={h}").ConfigureAwait(false)); if (got is not null) _design = got; _designAt = Environment.TickCount64; }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
                finally { _fetchingDesign = false; }
            });
        }
        _tick++;
    }

    /// <summary>The buff list of the page, pushed by the hub.</summary>
    public void OnState(PageState s)
    {
        var list = new List<BuffTile>();
        if (s.Sharing && s.At != 0)
            foreach (var b in s.Buffs ?? [])
                if (b?.Cls is "on" or "low") list.Add(new BuffTile(b.Name ?? "", b.Cls == "low", (b.Status ?? "").Split(" \u00b7 ")[0].TrimStart('~'), b.Icon ?? ""));
        _buffs = list; _buffsAt = Environment.TickCount64;
    }

    /// <summary>With the hub gone nothing it sent is kept.</summary>
    public void Connected(bool on)
    {
        _connected = on;
        if (!on) { _reading = null; _buffs = []; } else { GameFonts.Retry(); GaugeSprites.Retry(); }
    }

    private void Frame() { lock (DrawLock.Gate) DrawFrame(); }

    private void DrawFrame()
    {
        var r = _reading; var d = _design;
        long now = Environment.TickCount64;
        if (_pushedAt == 0 || now - _pushedAt > Aura.VitalsHold.Ms) r = null;
        if (_buffs.Count > 0 && !Freshness.Alive(_buffsAt, now)) _buffs = [];
        if (!_visible || !Enabled || r is null || !r.Sharing || r.AgeMs is < 0 or >= 5000 || d is null || _w <= 0 || d.W != _w || d.H != _h) { Clear(); return; }
        var key = $"{d.Rev}|{r.Hp}|{r.Mp}|{r.ExpCur}|{r.ExpPct}|{(long?)r.PerHour}|{(long?)(r.EtaMs / 1000)}|{r.Gained}|{r.Remaining}|{r.LevelUps}|{r.Level}|{d.Level}|{(long?)(r.ElapsedMs / 1000)}|{_w}x{_h}|{GameFonts.Ready}|{GaugeSprites.Ready}|{Icons.Version}|{string.Join(',', _buffs.Select(b => b.Name + b.Left + b.Low))}";
        if (key == _drawn && !_cleared) return; _drawn = key;
        var union = d.Panel ?? Rectangle.Empty; foreach (var p in d.Parts) union = union.IsEmpty ? p.R : Rectangle.Union(union, p.R);
        if (d.Style == "game" && d.Panel is { } bp && (int)Math.Round(r.Level ?? d.Level) > 0) { int bs = Math.Max(1, (int)Math.Round(d.K)); union = Rectangle.Union(union, new Rectangle(Math.Max(0, bp.X - 76 * bs), bp.Y, 74 * bs, 34 * bs)); }
        var buffs = _buffs; Rectangle row = Rectangle.Empty; int bsz = Math.Max(8, (int)Math.Round(d.BuffSize * d.K)), bgap = Math.Max(2, (int)Math.Round(4 * d.K));
        if (buffs.Count > 0 && d.BuffShow && !union.IsEmpty) { row = BuffSlot(d, union, buffs.Count, bsz, bgap); union = Rectangle.Union(union, row); }
        union.Inflate(3, 3); union.Intersect(new Rectangle(0, 0, _w, _h)); if (union.Width < 1 || union.Height < 1) { Clear(); return; }
        using var bmp = new Bitmap(union.Width, union.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.Transparent); g.TranslateTransform(-union.X, -union.Y); Draw(g, d, r); if (!row.IsEmpty) DrawBuffs(g, row, bsz, bgap, buffs, (float)d.K); }
        Push(bmp, union.Location, (byte)Math.Round(d.Opacity * 2.55)); _cleared = false; Showing = true;
    }

    // ---- the Maple look: cream frame, navy body, grooved gauges with banded fills, Tahoma labels, the game's own number font
    private static readonly Color Cream = Theme.MapleTokens.Cream, Gold = Theme.MapleTokens.Gold, Ink = Theme.MapleTokens.Ink;
    private static readonly Color[] HpBands = Theme.MapleTokens.HpBands;
    private static readonly Color[] MpBands = Theme.MapleTokens.MpBands;
    private static readonly Color[] XpBands = Theme.MapleTokens.XpBands;
    private static readonly double[] BandAt = [0, 0.22, 0.55, 0.82, 1];

    /// <summary>Where the row of buffs goes: under the bars (auto), or placed like the group by an anchor and an offset in percent of the window. The same arithmetic as buffSlot in vitals-layout.mjs.</summary>
    private Rectangle BuffSlot(HudDesign d, Rectangle bars, int n, int sz, int gap)
    {
        int w = n * (sz + gap) - gap, h = sz + sz / 2, x, y;
        if (d.BuffAnchor == "auto") { x = Math.Min(d.Panel?.X ?? bars.X, Math.Max(0, _w - w)); y = Math.Min(bars.Bottom + (int)Math.Round(6 * d.K), Math.Max(0, _h - h)); }
        else
        {
            string a = d.BuffAnchor; double fx = a.EndsWith("left") ? 0 : a.EndsWith("right") ? 1 : 0.5, fy = a.StartsWith("top") ? 0 : a.StartsWith("bottom") ? 1 : 0.5;
            x = (int)Math.Round(Math.Min(Math.Max(0, fx * (_w - w) + d.BuffDx / 100 * _w), Math.Max(0, _w - w))); y = (int)Math.Round(Math.Min(Math.Max(0, fy * (_h - h) + d.BuffDy / 100 * _h), Math.Max(0, _h - h)));
        }
        return new Rectangle(x, y, w, h);
    }

    /// <summary>The running buffs as a row of pictures with the time left under each; a buff about to end has a gold frame.</summary>
    private void DrawBuffs(Graphics g, Rectangle row, int sz, int gap, List<BuffTile> buffs, float k)
    {
        g.InterpolationMode = InterpolationMode.NearestNeighbor; using var font = new Font("Tahoma", Math.Max(8f, 9f * k), FontStyle.Bold, GraphicsUnit.Pixel); using var shadow = new SolidBrush(Color.Black); using var ink = new SolidBrush(Color.White);
        for (int i = 0; i < buffs.Count; i++)
        {
            var b = buffs[i]; var cell = new Rectangle(row.X + i * (sz + gap), row.Y, sz, sz); var bmp = Icons.Cached(b.Icon, out var known); if (!known) Icons.Warm([b.Icon]);
            using (var back = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillRectangle(back, cell);
            if (bmp is not null) g.DrawImage(bmp, cell);
            else g.DrawString(b.Name.Length > 2 ? b.Name[..2] : b.Name, font, ink, cell.X + 2, cell.Y + sz / 3);
            if (b.Low) { using var pen = new Pen(Color.FromArgb(232, 185, 48), 2); g.DrawRectangle(pen, cell.X, cell.Y, sz - 1, sz - 1); }
            var tr = new RectangleF(cell.X - 2, cell.Bottom + 1, sz + 4, font.Height); using var fmt = new StringFormat { Alignment = StringAlignment.Center };
            g.DrawString(b.Left, font, shadow, new RectangleF(tr.X + 1, tr.Y + 1, tr.Width, tr.Height), fmt); g.DrawString(b.Left, font, ink, tr, fmt);
        }
    }

    private static void Draw(Graphics g, HudDesign d, VitalsReading r)
    {
        g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.Half; g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
        bool game = d.Style == "game" && GaugeSprites.Ready, maple = d.Style == "maple" || (d.Style == "game" && !game); float k = (float)d.K; int px(double v) => Math.Max(1, (int)Math.Round(v * k));
        if (d.Panel is { } pn)
        {
            if (game) { GaugeSprites.DrawPanel(g, pn, Math.Max(1f, (float)Math.Round(k))); int lv = (int)Math.Round(r.Level ?? d.Level); if (lv > 0) GaugeSprites.DrawBadge(g, pn, lv, k); }
            else if (maple)
            {
                using (var br = new LinearGradientBrush(pn, Color.FromArgb(58, 74, 107), Color.FromArgb(24, 32, 58), 90f)) g.FillRectangle(br, pn);
                int t = px(1); using var o = new Pen(Color.FromArgb(13, 18, 32), px(2)); g.DrawRectangle(o, pn.X + px(1), pn.Y + px(1), pn.Width - px(2) - 1, pn.Height - px(2) - 1);
                using var c1 = new Pen(Cream, t); g.DrawRectangle(c1, pn.X + px(2), pn.Y + px(2), pn.Width - px(4) - 1, pn.Height - px(4) - 1);
                using var c2 = new Pen(Theme.MapleTokens.FrameInner, t); g.DrawRectangle(c2, pn.X + px(3), pn.Y + px(3), pn.Width - px(6) - 1, pn.Height - px(6) - 1);
            }
            else { using var br = new SolidBrush(Color.FromArgb(200, 12, 14, 16)); g.FillRectangle(br, pn); using var pen = new Pen(Color.FromArgb(60, 255, 255, 255)); g.DrawRectangle(pen, pn.X, pn.Y, pn.Width - 1, pn.Height - 1); }
        }
        foreach (var p in d.Parts)
        {
            if (p.Id == "stats") { DrawStats(g, p, r, maple, k); continue; }
            var bar = p.Id switch { "hp" => r.Hp, "mp" => r.Mp, _ => r.ExpCur is { } ec ? new VitalsBar(ec, 0, r.ExpPct ?? 0) : null };
            // a value not read: the gauge stays, empty and without numbers
            DrawBar(g, p, bar ?? new VitalsBar(0, 0, 0), p.Id, bar is null ? "none" : d.BarText.GetValueOrDefault(p.Id, "both"), maple, game, k);
        }
    }

    private static void DrawBar(Graphics g, HudPart p, VitalsBar b, string kind, string textMode, bool maple, bool game, float k)
    {
        var rc = p.R; int one = Math.Max(1, (int)Math.Round(k));
        double pct = Math.Clamp(b.Pct, 0, 100); var bands = kind == "hp" ? HpBands : kind == "mp" ? MpBands : XpBands;
        bool sprite = game && GaugeSprites.Draw(g, kind, rc, pct);
        if (sprite)
        {
            // the classic status bar: the HP / MP / EXP word on the gauge, numbers in its own bitmap font at the right: [cur/max] for HP and MP, cur[pct%] for EXP
            double gs = Math.Max(1, Math.Round(rc.Height / 16.0)); GaugeSprites.DrawLabel(g, kind, rc, gs);
            string p2 = pct.ToString(kind == "exp" ? "0.00" : "0", CultureInfo.InvariantCulture), raw = textMode == "none" ? "" : kind == "exp" ? (textMode == "percent" ? $"[{p2}%]" : $"{b.Cur:0}{(textMode == "both" ? $"[{p2}%]" : "")}") : (textMode == "percent" ? $"[{p2}%]" : $"[{b.Cur:0}/{b.Max:0}]");
            var m2 = GameFonts.Measure(raw, "statusbar-gauge", gs);
            if (!m2.IsEmpty) GameFonts.Draw(g, raw, "statusbar-gauge", rc.Right - m2.Width - (int)Math.Round(6 * gs), rc.Y + (rc.Height - m2.Height) / 2, gs);
            return;
        }
        {
        if (maple) { using var rim = new Pen(Theme.MapleTokens.Rim, one); g.DrawRectangle(rim, rc.X - one, rc.Y - one, rc.Width + one * 2 - 1, rc.Height + one * 2 - 1); }
        using (var br = new SolidBrush(Ink)) g.FillRectangle(br, rc);
        int fw = (int)Math.Round((rc.Width - one * 2) * pct / 100), fh = rc.Height - one * 2, fx = rc.X + one, fy = rc.Y + one;
        if (fw > 0)
        {
            if (maple) for (int i = 0; i < 4; i++) { int y0 = fy + (int)Math.Round(fh * BandAt[i]), y1 = fy + (int)Math.Round(fh * BandAt[i + 1]); using var br = new SolidBrush(bands[i]); g.FillRectangle(br, fx, y0, fw, Math.Max(1, y1 - y0)); }
            else { using var br = new SolidBrush(bands[1]); g.FillRectangle(br, fx, fy, fw, fh); }
        }
        if (maple) { using var tick = new Pen(Color.FromArgb(70, 0, 0, 0), 1); for (int i = 1; i < 10; i++) { int x = fx + (rc.Width - one * 2) * i / 10; g.DrawLine(tick, x, fy, x, fy + fh); } }
        using (var line = new Pen(Color.Black, one)) g.DrawRectangle(line, rc.X, rc.Y, rc.Width - 1, rc.Height - 1);
        }
        // labels: Tahoma bold, white with a dark outline; the value in the game's own font
        float fs = Math.Max(8f, rc.Height * 0.5f); using var tag = new Font("Tahoma", fs, FontStyle.Bold, GraphicsUnit.Pixel);
        string label = kind.ToUpperInvariant(); Shadow(g, label, tag, Color.FromArgb(255, 246, 214), rc.X + (int)(5 * k), rc.Y + (rc.Height - (int)fs) / 2 - 1, one);
        bool showVal = textMode is "both" or "value", showPct = textMode is "both" or "percent";
        int tx = rc.X + (int)(40 * k);
        if (showVal)
        {
            string raw = kind == "exp" ? $"{b.Cur:0}" : $"{b.Cur:0}/{b.Max:0}", font = kind == "exp" ? "mainbar-exp" : "mainbar-gauge"; double sc = Math.Max(0.5, rc.Height / 12.0);
            var m = GameFonts.Measure(raw, font, sc);
            if (!m.IsEmpty) GameFonts.Draw(g, raw, font, tx, rc.Y + (rc.Height - m.Height) / 2, sc);
            else Shadow(g, kind == "exp" ? $"{b.Cur:N0}" : $"{b.Cur:N0} / {b.Max:N0}", tag, Color.White, tx, rc.Y + (rc.Height - (int)fs) / 2 - 1, one);
        }
        if (showPct)
        {
            string t = $"{pct.ToString(kind == "exp" ? "0.00" : "0", CultureInfo.InvariantCulture)}%"; var sz = g.MeasureString(t, tag);
            Shadow(g, t, tag, Color.White, rc.Right - (int)sz.Width - (int)(4 * k), rc.Y + (rc.Height - (int)fs) / 2 - 1, one);
        }
    }

    private static void DrawStats(Graphics g, HudPart p, VitalsReading r, bool maple, float k)
    {
        int one = Math.Max(1, (int)Math.Round(k));
        foreach (var c in p.Cells)
        {
            string v = c.Id switch { "perHour" => Short(r.PerHour), "toLevel" => Duration(r.EtaMs), "gained" => Short(r.Gained), "left" => Short(r.Remaining), "levelUps" => $"{r.LevelUps ?? 0:0}", "session" => Duration(r.ElapsedMs), _ => "—" };
            float fs = Math.Max(8f, c.R.Height * 0.62f); using var f = new Font("Tahoma", fs, FontStyle.Regular, GraphicsUnit.Pixel); using var fb = new Font("Tahoma", fs, FontStyle.Bold, GraphicsUnit.Pixel);
            int y = c.R.Y + (c.R.Height - (int)fs) / 2 - 1;
            Shadow(g, c.Label, f, maple ? Cream : Color.FromArgb(180, 186, 196), c.R.X + (int)(5 * k), y, one);
            var sz = g.MeasureString(v, fb); Shadow(g, v, fb, maple ? Gold : Color.FromArgb(232, 185, 48), c.R.Right - (int)sz.Width - (int)(4 * k), y, one);
            if (maple) { using var dot = new Pen(Color.FromArgb(90, Cream), 1) { DashStyle = DashStyle.Dot }; g.DrawLine(dot, c.R.X + one * 3, c.R.Bottom - 1, c.R.Right - one * 3, c.R.Bottom - 1); }
        }
    }

    private static void Shadow(Graphics g, string text, Font f, Color c, int x, int y, int o)
    {
        using var s = new SolidBrush(Color.Black); foreach (var (dx, dy) in new[] { (o, o), (-o, 0), (0, -o), (o, 0), (0, o) }) g.DrawString(text, f, s, x + dx, y + dy);
        using var b = new SolidBrush(c); g.DrawString(text, f, b, x, y);
    }

    /// <summary>4,300,000 -> "4.30 M", 12,345 -> "12.3 k" (as the web page shows them).</summary>
    internal static string Short(double? n)
    {
        if (n is not { } v || double.IsNaN(v)) return "—"; var a = Math.Abs(v); var c = CultureInfo.InvariantCulture;
        return a >= 1e9 ? (v / 1e9).ToString("0.00", c) + " B" : a >= 1e6 ? (v / 1e6).ToString(a >= 1e7 ? "0.0" : "0.00", c) + " M" : a >= 1e4 ? (v / 1e3).ToString("0.0", c) + " k" : Math.Round(v).ToString("N0", c);
    }
    internal static string Duration(double? ms)
    {
        if (ms is not { } v || double.IsNaN(v)) return "—"; int s = (int)Math.Round(v / 1000), d = s / 86400, h = s % 86400 / 3600, m = s % 3600 / 60;
        return d > 0 ? $"{d} d {h} h" : h > 0 ? $"{h} h {m} min" : m > 0 ? $"{m} min {s % 60} s" : $"{s} s";
    }

    private void Clear()
    {
        if (_cleared || _hwnd == IntPtr.Zero) { Showing = false; return; }
        using var bmp = new Bitmap(1, 1, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); Push(bmp, new Point(0, 0), 0); _cleared = true; Showing = false; _drawn = "";
    }

    private void Push(Bitmap bmp, Point at, byte opacity)
    {
        var screen = GetDC(IntPtr.Zero); var mem = Win32.CreateCompatibleDC(screen);
        var hb = bmp.GetHbitmap(Color.FromArgb(0)); var old = Win32.SelectObject(mem, hb);
        try
        {
            var size = new SIZE { cx = bmp.Width, cy = bmp.Height }; var src = new Win32.POINT(); var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = opacity, AlphaFormat = 1 };
            var dst = new Win32.POINT { X = _gx + at.X, Y = _gy + at.Y };
            UpdateLayeredWindow(_hwnd, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);
        }
        finally { Win32.SelectObject(mem, old); Win32.DeleteObject(hb); Win32.DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen); }
    }

    /// <summary>Sits on the game's client area, or hides when the game is closed or minimised.</summary>
    private void Follow()
    {
        Place();
        _events?.Watch();
    }

    private void Place()
    {
        if (_game == IntPtr.Zero || !Win32.IsWindow(_game) || Win32.IsIconic(_game) || !GameWindow.Is(_game, GameTitle)) _game = GameWindow.Find(GameTitle);
        if (_game == IntPtr.Zero || !Enabled || !Win32.GetClientRect(_game, out var rc) || rc.Right <= 0 || rc.Bottom <= 0)
        {
            if (_visible) { Clear(); Win32.ShowWindow(_hwnd, Win32.SW_HIDE); _visible = false; }
            return;
        }
        var p = new Win32.POINT(); Win32.ClientToScreen(_game, ref p);
        if (_w != rc.Right || _h != rc.Bottom || _gx != p.X || _gy != p.Y) _drawn = "";
        _w = rc.Right; _h = rc.Bottom; _gx = p.X; _gy = p.Y;
        OverlayZ.Place(_hwnd, _game);
        _visible = true;
    }

    public void ResetGame() => _game = IntPtr.Zero;
    /// <summary>A reading pushed by the hub: kept, and the window thread is told to draw it now.</summary>
    public void Push(string json)
    {
        try { _reading = Held(VitalsReading.Parse(json)); _pushedAt = Environment.TickCount64; } catch (JsonException) { return; }
        if (_hwnd != IntPtr.Zero) Win32.PostMessageW(_hwnd, Win32.WM_APP + 3, 0, 0);
    }

    private VitalsReading? Held(VitalsReading? r) { lock (_hold) return r is null ? null : _hold.Fill(r, Environment.TickCount64); }

    public void Dispose() { if (_hwnd != IntPtr.Zero) Win32.PostMessageW(_hwnd, Win32.WM_APP + 2, 0, 0); _thread.Join(1000); }

    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref Win32.POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref Win32.POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
}
