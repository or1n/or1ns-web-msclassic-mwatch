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
    private static Bitmap? _badge; private static readonly Bitmap?[] _digits = new Bitmap?[10]; private static Bitmap? _panel; private static readonly Dictionary<string, Bitmap> _labels = new();
    public static bool Ready => _all is not null && _panel is not null && _badge is not null && _labels.Count == 3;

    /// <summary>The status bar's own dark rounded bar (canvas:backgrnd1, cut by tools/hud/make-panel-sprites.mjs) as a 9-slice with 8 px corners; k is the whole-number scale.</summary>
    public static void DrawPanel(Graphics g, Rectangle r, float k)
    {
        if (_panel is null) return; int c = Math.Max(1, (int)Math.Round(8 * k)), sw = _panel.Width, sh = _panel.Height, mw = Math.Max(0, r.Width - 2 * c), mh = Math.Max(0, r.Height - 2 * c);
        int[] sx = { 0, 8, sw - 8 }, sWid = { 8, sw - 16, 8 }, sy = { 0, 8, sh - 8 }, sHei = { 8, sh - 16, 8 };
        float[] dx = { r.X, r.X + c, r.Right - c }, dWid = { c, mw, c }, dy = { r.Y, r.Y + c, r.Bottom - c }, dHei = { c, mh, c };
        for (int j = 0; j < 3; j++) for (int i = 0; i < 3; i++) if (dWid[i] > 0 && dHei[j] > 0) SharpScale.Draw(g, _panel, new RectangleF(dx[i], dy[j], dWid[i], dHei[j]), new Rectangle(sx[i], sy[j], sWid[i], sHei[j]));
    }

    /// <summary>The status bar's "LV." plate with the level in its own digit font, left of the panel (same placement as the web overlay).</summary>
    public static void DrawBadge(Graphics g, Rectangle panel, int level, float k)
    {
        if (_badge is null || level < 1 || _digits.Any(d => d is null)) return; int s = Math.Max(1, (int)Math.Round(k)); string str = level.ToString(CultureInfo.InvariantCulture);
        int bx = Math.Max(0, panel.X - 76 * s), by = panel.Y, x0 = Math.Max(30, 46 - 11 * (str.Length - 2));
        SharpScale.Draw(g, _badge, new RectangleF(bx, by, 74 * s, 34 * s), new Rectangle(0, 0, 74, 34));
        for (int n = 0; n < str.Length; n++) { var dg = _digits[str[n] - '0']!; SharpScale.Draw(g, dg, new RectangleF(bx + (x0 + n * 11) * s, by + 11 * s, 11 * s, 13 * s), new Rectangle(0, 0, dg.Width, dg.Height)); }
    }

    /// <summary>The HP, MP or EXP word of the status bar, drawn on the gauge at its left, scale sf.</summary>
    public static void DrawLabel(Graphics g, string kind, Rectangle rc, double sf)
    {
        if (!_labels.TryGetValue(kind, out var b)) return; int h = (int)Math.Round(b.Height * sf), w = (int)Math.Round(b.Width * sf);
        SharpScale.Draw(g, b, new RectangleF(rc.X + (int)Math.Round(5 * sf), rc.Y + (rc.Height - h) / 2f, w, h), new Rectangle(0, 0, b.Width, b.Height));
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
                foreach (var kind in new[] { "hp", "mp", "exp" }) _labels[kind] = await One($"label-{kind}").ConfigureAwait(false);
                _badge = await One("lv-badge").ConfigureAwait(false);
                for (int dgt = 0; dgt < 10; dgt++) { var b2 = await http.GetByteArrayAsync($"data/sprites/ui/StatusBar/lvNumber/{dgt}.png").ConfigureAwait(false); using var m2 = new MemoryStream(b2); using var t2 = System.Drawing.Image.FromStream(m2); _digits[dgt] = new Bitmap(t2); }
                _all = all;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ArgumentException) { }
            finally { _loading = false; }
        });
    }

    /// <summary>Draws the gauge in rc (the box the layout gave it) at the scale that fits its height (any factor, sharp); false when the pictures are not loaded yet.</summary>
    public static bool Draw(Graphics g, string kind, Rectangle rc, double pct)
    {
        if (_all is null || !_all.TryGetValue(kind, out var p)) return false;
        // any scale, sharp: the frame is 16 px tall, the box decides the factor (SharpScale keeps every source pixel a clean block)
        double sf = Math.Max(1, Math.Round(rc.Height / 16.0)); int fh = (int)Math.Round(16 * sf), y = rc.Y + (rc.Height - fh) / 2, w = rc.Width, fw = p.Frame.Width, edge = Math.Max(1, (int)Math.Round(4 * sf)), one = Math.Max(1, (int)Math.Round(sf)), inner = (int)Math.Round(14 * sf);
        using (var back = new SolidBrush(Color.FromArgb(150, 14, 16, 26))) g.FillRectangle(back, rc.X + one, y + one, Math.Max(0, w - 2 * one), inner);
        double c = Math.Clamp(pct, 0, 100) / 100; int srcW = (int)Math.Round(p.Fill.Width * c), dstW = (int)Math.Round((w - 2 * one) * c);
        if (srcW > 0 && dstW > 0) SharpScale.Draw(g, p.Fill, new RectangleF(rc.X + one, y + one, dstW, inner), new Rectangle(0, 0, srcW, p.Fill.Height));
        SharpScale.Draw(g, p.Frame, new RectangleF(rc.X, y, edge, fh), new Rectangle(0, 0, 4, 16));
        SharpScale.Draw(g, p.Frame, new RectangleF(rc.X + edge, y, Math.Max(0, w - 2 * edge), fh), new Rectangle(4, 0, fw - 8, 16));
        SharpScale.Draw(g, p.Frame, new RectangleF(rc.Right - edge, y, edge, fh), new Rectangle(fw - 4, 0, 4, 16));
        return true;
    }
}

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
    public static Size Measure(string text, string font, double scale)
    {
        if (_fonts is null || !_fonts.TryGetValue(font, out var f)) return Size.Empty; int w = 0; foreach (var c in text) if (f.Glyphs.TryGetValue(c.ToString(), out var g)) w += g.W;
        return new Size((int)Math.Round(w * scale), (int)Math.Round(f.Height * scale));
    }
    public static void Draw(Graphics g, string text, string font, int x, int y, double scale)
    {
        if (_fonts is null || !_fonts.TryGetValue(font, out var f)) return;
        double pen = x;
        foreach (var c in text)
        {
            if (!f.Glyphs.TryGetValue(c.ToString(), out var gl)) continue;
            // each glyph lands on a whole device pixel (rounded from the running position), so digits never blur into each other
            SharpScale.Draw(g, f.Atlas, new RectangleF((float)Math.Round(pen), y + (float)Math.Round(gl.Oy * scale), (float)Math.Round(gl.W * scale), (float)Math.Round(gl.H * scale)), new Rectangle(gl.AtlasX, 0, gl.W, gl.H));
            pen += gl.W * scale;
        }
    }
}
