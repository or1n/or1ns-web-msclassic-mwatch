using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace MWatch.Services;
/// <summary>The game's own HP, MP and EXP gauge pictures (the hub cuts them from the status bar: tools/hud/make-gauge-sprites.mjs): a 16 px frame that stretches in three slices over a 14 px fill cut at the percentage, any scale, sharp (SharpScale).</summary>
internal static class GaugeSprites
{
    private sealed record Pair(Bitmap Frame, Bitmap Fill);
    private static Dictionary<string, Pair>? _all; private static bool _loading;
    private static Bitmap? _back; private static Bitmap? _badge; private static readonly Bitmap?[] _digits = new Bitmap?[10]; private static Bitmap? _panel; private static readonly Dictionary<string, Bitmap> _labels = new();
    public static bool Ready => _all is not null && _panel is not null && _badge is not null && _labels.Count == 3;

    /// <summary>The status bar's own dark rounded bar (canvas:backgrnd1, cut by tools/hud/make-panel-sprites.mjs) as a 9-slice with 8 px corners; k is the whole-number scale.</summary>
    public static void DrawPanel(Graphics g, Rectangle r, float k)
    {
        if (_panel is null) return; int c = Math.Max(1, (int)Math.Round(8 * k)), sw = _panel.Width, sh = _panel.Height, mw = Math.Max(0, r.Width - 2 * c), mh = Math.Max(0, r.Height - 2 * c);
        int[] sx = { 0, 8, sw - 8 }, sWid = { 8, sw - 16, 8 }, sy = { 0, 8, sh - 8 }, sHei = { 8, sh - 16, 8 };
        float[] dx = { r.X, r.X + c, r.Right - c }, dWid = { c, mw, c }, dy = { r.Y, r.Y + c, r.Bottom - c }, dHei = { c, mh, c };
        for (int j = 0; j < 3; j++) for (int i = 0; i < 3; i++) if (dWid[i] > 0 && dHei[j] > 0) SharpScale.Draw(g, _panel, new RectangleF(dx[i], dy[j], dWid[i], dHei[j]), new Rectangle(sx[i], sy[j], sWid[i], sHei[j]));
    }

    /// <summary>The panel inset by 1 k with ONE thin dark outline in the margin (as the game's UI and web drawPanel); nothing leaves r.</summary>
    public static void DrawPanelOutlined(Graphics g, Rectangle r, int k)
    {
        DrawPanel(g, new Rectangle(r.X + k, r.Y + k, Math.Max(0, r.Width - 2 * k), Math.Max(0, r.Height - 2 * k)), k);
        float d = 10 * k; var q = new RectangleF(r.X + k / 2f, r.Y + k / 2f, r.Width - k, r.Height - k); if (q.Width <= d || q.Height <= d) return;
        using var path = new System.Drawing.Drawing2D.GraphicsPath(); path.AddArc(q.X, q.Y, d, d, 180, 90); path.AddArc(q.Right - d, q.Y, d, d, 270, 90); path.AddArc(q.Right - d, q.Bottom - d, d, d, 0, 90); path.AddArc(q.X, q.Bottom - d, d, d, 90, 90); path.CloseFigure();
        var sm = g.SmoothingMode; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; using var pen = new Pen(Color.FromArgb(20, 22, 26), k); g.DrawPath(pen, path); g.SmoothingMode = sm;
    }

    /// <summary>The status bar's "LV." plate with the level in its own digit font, left of the panel (same placement as the web overlay).</summary>
    public static void DrawBadge(Graphics g, Rectangle panel, int level, float k)
    {
        if (_badge is null || level < 1 || _digits.Any(d => d is null)) return; int s = Math.Max(1, (int)Math.Round(k)); string str = level.ToString(CultureInfo.InvariantCulture);
        int bx = Math.Max(0, panel.X - 76 * s), by = panel.Y, x0 = Math.Max(30, 46 - 11 * (str.Length - 2));
        SharpScale.Draw(g, _badge, new RectangleF(bx, by, 74 * s, 34 * s), new Rectangle(0, 0, 74, 34));
        for (int n = 0; n < str.Length; n++) { var dg = _digits[str[n] - '0']!; SharpScale.Draw(g, dg, new RectangleF(bx + (x0 + n * 11) * s, by + 11 * s, 11 * s, 13 * s), new Rectangle(0, 0, dg.Width, dg.Height)); }
    }

    /// <summary>Width of the HP / MP / EXP word picture at scale 1 (0 until loaded).</summary>
    public static int LabelWidth(string kind) => _labels.TryGetValue(kind, out var b) ? b.Width : 0;

    /// <summary>The "LV." plate with the level in the orange digit boxes at (x, y), whole-number scale k (the status bar's level box).</summary>
    public static void DrawLevelBox(Graphics g, int x, int y, int level, int k)
    {
        if (_badge is null || _digits.Any(d => d is null)) return; SharpScale.Draw(g, _badge, new RectangleF(x, y, 74 * k, 34 * k), new Rectangle(0, 0, 74, 34)); if (level < 1) return;
        string str = level.ToString(CultureInfo.InvariantCulture); int x0 = Math.Max(30, 46 - 11 * (str.Length - 2));
        for (int n = 0; n < str.Length; n++) { var dg = _digits[str[n] - '0']!; SharpScale.Draw(g, dg, new RectangleF(x + (x0 + n * 11) * k, y + 11 * k, 11 * k, 13 * k), new Rectangle(0, 0, dg.Width, dg.Height)); }
    }

    /// <summary>The HP, MP or EXP word of the status bar, drawn on the gauge at its left, scale sf.</summary>
    /// <summary>The HP / MP / EXP word at (x, y), scale k.</summary>
    public static void DrawLabelAt(Graphics g, string kind, float x, float y, float k, Color? ink = null)
    {
        if (!_labels.TryGetValue(kind, out var b)) return; if (ink is { } c) b = Inked(kind, b, c); SharpScale.Draw(g, b, new RectangleF(x, y, b.Width * k, b.Height * k), new Rectangle(0, 0, b.Width, b.Height));
    }
    public static void DrawLabel(Graphics g, string kind, Rectangle rc, double sf)
    {
        if (!_labels.TryGetValue(kind, out var b)) return; int h = (int)Math.Round(b.Height * sf), w = (int)Math.Round(b.Width * sf);
        SharpScale.Draw(g, b, new RectangleF(rc.X + (int)Math.Round(5 * sf), rc.Y + (rc.Height - h) / 2f, w, h), new Rectangle(0, 0, b.Width, b.Height));
    }
    /// <summary>Columns where the word pictures are cut between their letters (web LABEL_CUTS).</summary>
    private static int[] Cuts(string kind) => kind == "exp" ? [8, 16] : kind == "mp" ? [11] : [9];
    public static double LabelSpacing(string kind, double track) => Cuts(kind).Length * track;
    /// <summary>The word at (x, y), scale k, its letters track picture pixels further apart; neighbouring slices share the edge column.</summary>
    public static void DrawLabelSpaced(Graphics g, string kind, float x, float y, float k, double track, Color? ink = null)
    {
        if (track == 0) { DrawLabelAt(g, kind, x, y, k, ink); return; }
        if (!_labels.TryGetValue(kind, out var b)) return; if (ink is { } c) b = Inked(kind, b, c);
        var cuts = Cuts(kind);
        for (int i = 0; i <= cuts.Length; i++)
        {
            int from = i == 0 ? 0 : cuts[i - 1], to = i < cuts.Length ? cuts[i] + 1 : b.Width;
            SharpScale.Draw(g, b, new RectangleF((float)(x + (from + i * track) * k), y, (to - from) * k, b.Height * k), new Rectangle(from, 0, to - from, b.Height));
        }
    }
    private static readonly Dictionary<(string, int), Bitmap> InkedLabels = new();
    /// <summary>The word picture with only its letter pixels, in one colour (cached): the white letters are unreadable on the white background.</summary>
    private static Bitmap Inked(string kind, Bitmap src, Color c)
    {
        lock (InkedLabels)
        {
            if (InkedLabels.TryGetValue((kind, c.ToArgb()), out var hit)) return hit;
            var o = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            for (int y = 0; y < src.Height; y++) for (int x = 0; x < src.Width; x++) { var p = src.GetPixel(x, y); if (p.A > 0 && MWatch.Aura.PanelRules.IsLetterPixel(p.R, p.G, p.B)) o.SetPixel(x, y, Color.FromArgb(p.A, c)); }
            return InkedLabels[(kind, c.ToArgb())] = o;
        }
    }

    public static void Load()
    {
        if (_all is not null || _loading) return; _loading = true;
        _ = Task.Run(async () =>
        {
            try
            {
                using var http = new HttpClient { BaseAddress = HubClient.Base, Timeout = TimeSpan.FromSeconds(5) }; var all = new Dictionary<string, Pair>();
                foreach (var kind in new[] { "hp", "mp", "exp" })
                {
                    async Task<Bitmap> Get(string name) { var bytes = await http.GetByteArrayAsync($"data/sprites/hud/gauge/{name}-{kind}.png").ConfigureAwait(false); using var ms = new MemoryStream(bytes); using var tmp = System.Drawing.Image.FromStream(ms); return new Bitmap(tmp); }
                    all[kind] = new Pair(await Get("frame").ConfigureAwait(false), await Get("fill").ConfigureAwait(false));
                }
                async Task<Bitmap> One(string file) { var bytes = await http.GetByteArrayAsync($"data/sprites/hud/gauge/{file}.png").ConfigureAwait(false); using var ms = new MemoryStream(bytes); using var tmp = System.Drawing.Image.FromStream(ms); return new Bitmap(tmp); }
                _panel = await One("panel").ConfigureAwait(false);
                { var bb = await http.GetByteArrayAsync("data/sprites/ui/StatusBar/gauge/canvas_gaugeBack.png").ConfigureAwait(false); using var bm = new MemoryStream(bb); using var bt = System.Drawing.Image.FromStream(bm); _back = new Bitmap(bt); }
                foreach (var kind in new[] { "hp", "mp", "exp" }) _labels[kind] = await One($"label-{kind}").ConfigureAwait(false);
                _badge = await One("lv-badge").ConfigureAwait(false);
                for (int dgt = 0; dgt < 10; dgt++) { var b2 = await http.GetByteArrayAsync($"data/sprites/ui/StatusBar/lvNumber/{dgt}.png").ConfigureAwait(false); using var m2 = new MemoryStream(b2); using var t2 = System.Drawing.Image.FromStream(m2); _digits[dgt] = new Bitmap(t2); }
                _all = all;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ArgumentException) { }
            finally { _loading = false; }
        });
    }

    /// <summary>The gauge pictures of a stat (frame, fill, trough), or null until loaded.</summary>
    public static (Bitmap Frame, Bitmap Fill, Bitmap? Back)? Pictures(string kind) => _all is not null && _all.TryGetValue(kind, out var p) ? (p.Frame, p.Fill, _back) : null;

    /// <summary>Draws the gauge in rc (the box the layout gave it) at the scale that fits its height (any factor, sharp); false when the pictures are not loaded yet.</summary>
    public static bool Draw(Graphics g, string kind, Rectangle rc, double pct)
    {
        if (_all is null || !_all.TryGetValue(kind, out var p)) return false;
        // any scale, sharp: the frame is 16 px tall, the box decides the factor (SharpScale keeps every source pixel a clean block)
        double sf = Math.Max(1, Math.Round(rc.Height / 16.0)); int fh = (int)Math.Round(16 * sf), y = rc.Y + (rc.Height - fh) / 2, w = rc.Width, fw = p.Frame.Width, edge = Math.Max(1, (int)Math.Round(4 * sf)), one = Math.Max(1, (int)Math.Round(sf)), inner = (int)Math.Round(14 * sf);
        if (_back is not null) SharpScale.Draw(g, _back, new RectangleF(rc.X + one, y + one, Math.Max(0, w - 2 * one), inner), new Rectangle(0, 1, 1, 14));
        else using (var back = new SolidBrush(Color.FromArgb(150, 14, 16, 26))) g.FillRectangle(back, rc.X + one, y + one, Math.Max(0, w - 2 * one), inner);
        double c = Math.Clamp(pct, 0, 100) / 100; int srcW = (int)Math.Round(p.Fill.Width * c), dstW = (int)Math.Round((w - 2 * one) * c);
        if (srcW > 0 && dstW > 0) SharpScale.Draw(g, p.Fill, new RectangleF(rc.X + one, y + one, dstW, inner), new Rectangle(0, 0, srcW, p.Fill.Height));
        SharpScale.Draw(g, p.Frame, new RectangleF(rc.X, y, edge, fh), new Rectangle(0, 0, 4, 16));
        SharpScale.Draw(g, p.Frame, new RectangleF(rc.X + edge, y, Math.Max(0, w - 2 * edge), fh), new Rectangle(4, 0, fw - 8, 16));
        SharpScale.Draw(g, p.Frame, new RectangleF(rc.Right - edge, y, edge, fh), new Rectangle(fw - 4, 0, 4, 16));
        return true;
    }
}

/// <summary>How a colour goes onto a glyph picture: Flat paints every pixel; Multiply colours the white ink and keeps the dark edge; Ink also drops the edge.</summary>
internal enum FontTint { Flat, Multiply, Ink }

/// <summary>The game's own number fonts (the hub keeps the glyph pictures it extracted): digits drawn pixel for pixel, whole-number scale, no smoothing.</summary>
internal static class GameFonts
{
    private sealed record Glyph(string Ch, int W, int H, int Oy, int AtlasX);
    private sealed record Font(int Height, Bitmap Atlas, Dictionary<string, Glyph> Glyphs);
    private static Dictionary<string, Font>? _fonts; private static bool _loading;

    public static bool Ready => _fonts is not null;
    public static void Load()
    {
        if (_fonts is not null || _loading) return; _loading = true;
        _ = Task.Run(async () =>
        {
            try
            {
                using var http = new HttpClient { BaseAddress = HubClient.Base, Timeout = TimeSpan.FromSeconds(5) };
                using var doc = JsonDocument.Parse(await http.GetStringAsync("data/game/vitals-fonts.json").ConfigureAwait(false)); var fonts = new Dictionary<string, Font>();
                foreach (var f in doc.RootElement.GetProperty("fonts").EnumerateObject())
                {
                    var bytes = await http.GetByteArrayAsync(f.Value.GetProperty("atlas").GetString()!.TrimStart('/')).ConfigureAwait(false);
                    using var ms = new MemoryStream(bytes); using var tmp = System.Drawing.Image.FromStream(ms); var atlas = new Bitmap(tmp); var gl = new Dictionary<string, Glyph>();
                    foreach (var g in f.Value.GetProperty("glyphs").EnumerateArray())
                        gl[g.GetProperty("ch").GetString()!] = new Glyph(g.GetProperty("ch").GetString()!, g.GetProperty("w").GetInt32(), g.GetProperty("h").GetInt32(), g.TryGetProperty("oy", out var oy) ? oy.GetInt32() : 0, g.GetProperty("atlasX").GetInt32());
                    fonts[f.Name] = new Font(f.Value.GetProperty("height").GetInt32(), atlas, gl);
                }
                _fonts = fonts;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or ArgumentException) { }
            finally { _loading = false; }
        });
    }

    /// <summary>Width and height of the text in pixels at the scale.</summary>
    public static Size Measure(string text, string font, double scale, double track = 0)
    {
        if (_fonts is null || !_fonts.TryGetValue(font, out var f)) return Size.Empty; double w = 0; int n = 0; foreach (var c in text) if (f.Glyphs.TryGetValue(c.ToString(), out var g)) { w += g.W; n++; }
        if (n > 1) w += (n - 1) * track;
        return new Size((int)Math.Round(w * scale), (int)Math.Round(f.Height * scale));
    }
    private static readonly Dictionary<(string, int, FontTint), Bitmap> Tints = new();
    /// <summary>The font atlas painted in one colour (cached): the font is white ink, the game shows its small values in yellow-green.</summary>
    private static Bitmap Tinted(string font, Bitmap atlas, Color c, FontTint mode)
    {
        lock (Tints)
        {
            if (Tints.TryGetValue((font, c.ToArgb(), mode), out var t)) return t; t = new Bitmap(atlas.Width, atlas.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using var gg = Graphics.FromImage(t); using var ia = new System.Drawing.Imaging.ImageAttributes();
            float r = c.R / 255f, gr = c.G / 255f, b = c.B / 255f, a = c.A / 255f;
            ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix(mode == FontTint.Flat
                ? new[] { new float[] { 0, 0, 0, 0, 0 }, [0, 0, 0, 0, 0], [0, 0, 0, 0, 0], [0, 0, 0, a, 0], [r, gr, b, 0, 1] }
                : new[] { new float[] { r, 0, 0, 0, 0 }, [0, gr, 0, 0, 0], [0, 0, b, 0, 0], [0, 0, 0, a, 0], [0, 0, 0, 0, 1] }));
            gg.DrawImage(atlas, new Rectangle(0, 0, atlas.Width, atlas.Height), 0, 0, atlas.Width, atlas.Height, GraphicsUnit.Pixel, ia); if (mode == FontTint.Ink) for (int y = 0; y < t.Height; y++) for (int x = 0; x < t.Width; x++) { var p = atlas.GetPixel(x, y); if (0.3 * p.R + 0.59 * p.G + 0.11 * p.B < 140) t.SetPixel(x, y, Color.Transparent); }
            Tints[(font, c.ToArgb(), mode)] = t; return t;
        }
    }
    public static void Draw(Graphics g, string text, string font, double x, double y, double scale, Color? tint = null, double track = 0, FontTint mode = FontTint.Flat)
    {
        if (_fonts is null || !_fonts.TryGetValue(font, out var f)) return; var atlas = tint is { } tc ? Tinted(font, f.Atlas, tc, mode) : f.Atlas;
        double pen = x;
        foreach (var c in text)
        {
            if (!f.Glyphs.TryGetValue(c.ToString(), out var gl)) continue;
            // SharpScale snaps each glyph to device pixels, so digits never blur into each other
            SharpScale.Draw(g, atlas, new RectangleF((float)pen, (float)(y + gl.Oy * scale), (float)(gl.W * scale), (float)(gl.H * scale)), new Rectangle(gl.AtlasX, 0, gl.W, gl.H));
            pen += (gl.W + track) * scale;
        }
    }
}
