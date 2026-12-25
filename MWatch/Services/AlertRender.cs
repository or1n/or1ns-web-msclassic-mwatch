using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text.RegularExpressions;

namespace MWatch.Services;

/// <summary>
/// Draws the alert exactly as the Alert design tab previews it (hub/web/overlay-render.mjs follows the same steps):
/// the same parts ({buff}, {key}), layout, effects and animation maths, all sized from the game window (W x H).
/// </summary>
public static partial class AlertRender
{
    public readonly record struct Anim(float Scale, float Alpha, float Dx, float Dy);

    public static Anim Animate(string anim, double t, float speed)
    {
        speed = Math.Max(0.2f, speed);
        double phase = t % speed / speed, wave = Math.Sin(phase * Math.PI * 2);
        return anim switch
        {
            "pulse" => new((float)(1 + 0.12 * wave), 1, 0, 0),
            "blink" => new(1, phase < 0.5 ? 1 : 0.15f, 0, 0),
            "bob" => new(1, 1, 0, (float)(-0.3 * (wave + 1) / 2)),
            "shake" => new(1, 1, (float)(0.12 * Math.Sin(phase * Math.PI * 4)), 0),
            "slide" => new(1, (float)Math.Min(1, t / speed), 0, (float)(0.4 * (1 - Math.Min(1, t / speed)))),
            _ => new(1, 1, 0, 0),
        };
    }

    private sealed record Run(string Part, string Text, Color Color, bool Bold, bool Italic, float Px, float Dx = 0, float Dy = 0);

    [GeneratedRegex(@"\{(buff|key|icon)\}")] private static partial Regex Token();

    /// <summary>Draws onto g (a W x H transparent bitmap). Returns the window opacity 0..1 (design opacity times the animation).</summary>
    public static float Draw(Graphics g, int W, int H, OverlayDesign d, string buff, string key, double t, System.Drawing.Image? icon = null) => Draw(g, W, H, d, buff, key, t, icon, out _);

    /// <summary>As Draw, and gives the area the text covers (without animation) in game-window pixels.</summary>
    public static float Draw(Graphics g, int W, int H, OverlayDesign d, string buff, string key, double t, System.Drawing.Image? icon, out RectangleF area)
    {
        var a = Animate(d.Anim, t, d.Speed);
        float unit = H / 1080f, baseFont = W * d.Size / 100f * a.Scale;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.CompositingQuality = CompositingQuality.HighQuality;

        // the parts
        var runs = new List<Run>(); int i = 0;
        foreach (Match m in Token().Matches(d.Text))
        {
            if (m.Index > i) runs.Add(Base(d, d.Text[i..m.Index], baseFont));
            var part = m.Groups[1].Value; var ts = d.Token(part);
            // icon mode: {buff} shows the buff's picture, {key} a keyboard key with the letter on it
            if (ts.Mode == "icon" && part == "buff") part = "icon";
            else if (ts.Mode == "icon" && part == "key") part = "keycap";
            runs.Add(new Run(part, part == "buff" || part == "icon" && m.Groups[1].Value == "buff" ? buff : part == "icon" ? "■" : key, Parse(ts.Color, Color.White), ts.Weight >= 600, ts.Italic, Math.Max(6, baseFont * (ts.Scale <= 0 ? 1 : ts.Scale)), ts.Dx, ts.Dy));
            i = m.Index + m.Length;
        }
        if (i < d.Text.Length) runs.Add(Base(d, d.Text[i..], baseFont));
        runs.RemoveAll(r => r.Text.Length == 0);

        FontFamily family;
        try { family = new FontFamily(d.Font); } catch (ArgumentException) { family = new FontFamily("Segoe UI"); }
        using var _ = family;
        var fmt = StringFormat.GenericTypographic;
        fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

        // widths (advance), centred like the canvas
        float WidthOf(Run r) { if (r.Part == "icon") return r.Px * 1.15f; if (r.Part == "keycap" && NoKey(r.Text)) return 0f; if (r.Part == "keycap") { var cap = KeyCaps.Get(r.Text); if (cap != null) return cap.Width * r.Px / cap.Height + r.Px * 0.15f; return KeyW(KeyLabel(r.Text)) / 26f * r.Px + r.Px * 0.15f; } using var f = new Font(family, r.Px, Style(r), GraphicsUnit.Pixel); return g.MeasureString(r.Text, f, PointF.Empty, fmt).Width; }
        var widths = runs.Select(WidthOf).ToList();
        float em = baseFont;
        if (d.Arr is { On: true } arrRaw)
        {
            var A = arrRaw.Clamped(); float gap = A.Gap * unit;
            var texts = runs.Where(r => r.Part is "text" or "buff").ToList();
            float textW = texts.Sum(WidthOf), textH = texts.Count > 0 ? texts.Max(r => r.Px) * 1.15f : 0f;
            float iconPx = baseFont * A.IconScale, keyPx = iconPx * A.KeyRatio;
            var ks = d.Token("key"); bool keyCap = ks.Mode == "icon";
            var icR = A.Icon ? new Run("icon", "■", Color.White, false, false, iconPx, d.Token("icon").Dx, d.Token("icon").Dy) : null;
            var kyR = A.Key && !NoKey(key) ? new Run(keyCap ? "keycap" : "key", key, Parse(ks.Color, Color.White), ks.Weight >= 600, ks.Italic, keyPx, ks.Dx, ks.Dy) : null;
            float icW = icR is null ? 0 : WidthOf(icR), kyW = kyR is null ? 0 : WidthOf(kyR);
            var L = AlertLinkedLayout.Compute(A, icR is not null, kyR is not null, icW, iconPx, kyW, keyPx * 1.15f, textW, textH, gap);
            float ox = W * d.X / 100f - L.Tw / 2 + a.Dx * em, oy = H * d.Y / 100f - L.Th / 2 + a.Dy * em;
            void Text(Run r, float x, float cy)
            {
                var st = Style(r); if (!family.IsStyleAvailable(st)) st = FontStyle.Regular;
                float emH = family.GetEmHeight(st), asc = family.GetCellAscent(st), tp = cy - r.Px / 2 - (asc - emH) / emH * r.Px;
                using var path = new GraphicsPath(); path.AddString(r.Text, family, (int)st, r.Px, new PointF(x, tp), fmt);
                DrawEffect(g, path, d, r, unit); using var fill = new SolidBrush(r.Color); g.FillPath(fill, path);
            }
            var steps = new List<(string Id, Action Go)>();
            if (texts.Count > 0) steps.Add(("text", () => { float x = ox + L.TextX, cy = oy + L.TextY + textH / 2; foreach (var r in texts) { Text(r, x + r.Dx * unit, cy + r.Dy * unit); x += WidthOf(r); } }));
            if (icR is not null) steps.Add(("icon", () => { var box = new RectangleF(ox + L.IconX + icR.Dx * unit, oy + L.IconY + icR.Dy * unit, icR.Px, icR.Px); BuffSlot.Load(); if (BuffSlot.Image is { } slot) SharpScale.Draw(g, slot, box); if (icon is not null) SharpScale.Draw(g, icon, box); else { using var ph = new SolidBrush(Color.FromArgb(51, 255, 255, 255)); g.FillRectangle(ph, box); } }));
            if (kyR is not null) steps.Add(("key", () => { float x = ox + L.KeyX + kyR.Dx * unit, cy = oy + L.KeyY + kyR.Px * 1.15f / 2 + kyR.Dy * unit; if (keyCap) DrawKeycap(g, kyR, x, cy); else Text(kyR, x, cy); }));
            foreach (var s in steps.OrderBy(s => s.Id == A.Front ? 1 : 0)) s.Go();   // stable: the chosen part is drawn last, on top
            area = new RectangleF(ox, oy, Math.Max(1, L.Tw), L.Th);
            return Math.Clamp(d.Opacity / 100f * a.Alpha, 0, 1);
        }
        // layout "stack": the buff's picture on its own row, centred, with the rest centred under it
        var idx = Enumerable.Range(0, runs.Count).ToList();
        var top = idx.Where(k => runs[k].Part == "icon").ToList(); var rest = idx.Where(k => runs[k].Part != "icon").ToList();
        var lines = d.Layout == "stack" && top.Count > 0 && rest.Count > 0 ? new List<List<int>> { top, rest } : new List<List<int>> { idx };
        var lh = lines.Select(l => l.Count == 0 ? 0 : l.Max(k => runs[k].Px) * 1.15f).ToList();
        float ly = H * d.Y / 100f + a.Dy * em - lh.Sum() / 2, minX = float.MaxValue, maxX = float.MinValue;
        for (int n = 0; n < lines.Count; n++)
        {
            float cy = ly + lh[n] / 2; ly += lh[n];
            float x = W * d.X / 100f - lines[n].Sum(k => widths[k]) / 2 + a.Dx * em;
            minX = Math.Min(minX, x); maxX = Math.Max(maxX, x + lines[n].Sum(k => widths[k]));
            foreach (int k in lines[n])
            {
                var r = runs[k]; var st = Style(r);
                float sx = x; x += r.Dx * unit; float cyy = cy; cy += r.Dy * unit;
                if (r.Part == "icon")
                {
                    var box = new RectangleF(x, cy - r.Px / 2, r.Px, r.Px);
                    BuffSlot.Load(); if (BuffSlot.Image is { } slot) SharpScale.Draw(g, slot, box);
                    if (icon is not null) SharpScale.Draw(g, icon, box);
                    else { using var ph = new SolidBrush(Color.FromArgb(51, 255, 255, 255)); g.FillRectangle(ph, box); }
                    x = sx + widths[k]; cy = cyy; continue;
                }
                if (r.Part == "keycap") { if (!NoKey(r.Text)) DrawKeycap(g, r, x, cy); x = sx + widths[k]; cy = cyy; continue; }
                if (!family.IsStyleAvailable(st)) st = FontStyle.Regular;
                float emH = family.GetEmHeight(st), asc = family.GetCellAscent(st);
                float tp = cy - r.Px / 2 - (asc - emH) / emH * r.Px;
                using var path = new GraphicsPath();
                path.AddString(r.Text, family, (int)st, r.Px, new PointF(x, tp), fmt);
                DrawEffect(g, path, d, r, unit);
                using (var fill = new SolidBrush(r.Color)) g.FillPath(fill, path);
                x = sx + widths[k]; cy = cyy;
            }
        }
        float totalH = lh.Sum();
        area = new RectangleF(minX, H * d.Y / 100f - totalH / 2, Math.Max(1, maxX - minX), totalH);
        return Math.Clamp(d.Opacity / 100f * a.Alpha, 0, 1);
    }

    /// <summary>A keyboard key in the game's key-config look: light key face, darker rim, dark letter.</summary>
    private static readonly Dictionary<string, string> KeyNames = new() { ["PageDown"] = "Pdn", ["PageUp"] = "Pup", ["Home"] = "Hm", ["Insert"] = "Ins", ["Delete"] = "Del", ["Control"] = "Ctrl", ["Escape"] = "ESC", ["Backspace"] = "Bksp", ["CapsLock"] = "Lock", ["ScrollLock"] = "Slk", ["Pause"] = "Brk", ["PrintScreen"] = "Psc", [" "] = "Space", ["ArrowUp"] = "^", ["ArrowDown"] = "v", ["ArrowLeft"] = "<", ["ArrowRight"] = ">" };
    /// <summary>No key known for this alert (the placeholder "your key"): nothing is drawn, rather than a key that says "your".</summary>
    private static bool NoKey(string t) => string.IsNullOrEmpty(t) || t == "your key";
    public static string KeyLabel(string k) => KeyNames.TryGetValue(k, out var v) ? v : k.Length == 1 ? k.ToUpperInvariant() : k.Length > 4 ? k[..4] : k;
    private static int KeyW(string label) => Math.Max(26, 8 + label.Length * 7);
    /// <summary>The game's key-binding key, drawn at its small real size and scaled up with hard pixels (overlay-render.mjs does the same).</summary>
    private static void DrawKeycap(Graphics g, Run r, float x, float cy)
    {
        var cap = KeyCaps.Get(r.Text);
        if (cap != null)
        {
            // the game's own key picture at any size, sharp (the same rule as every other picture here)
            float sc = r.Px / cap.Height; SharpScale.Draw(g, cap, new RectangleF(x, cy - r.Px / 2f, cap.Width * sc, r.Px)); return;
        }
        string label = KeyLabel(r.Text); int kw = KeyW(label), kh = 26;
        using var bmp = new Bitmap(kw, kh, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var k = Graphics.FromImage(bmp))
        {
            void Fill(int c, int fx, int fy, int fw, int fh) { using var b = new SolidBrush(Color.FromArgb(c | unchecked((int)0xFF000000))); k.FillRectangle(b, fx, fy, fw, fh); }
            Fill(0x4b5160, 1, 0, kw - 2, kh); Fill(0x4b5160, 0, 1, kw, kh - 2);
            Fill(0xa9afba, 1, 1, kw - 2, kh - 2);
            Fill(0xf7f8fa, 2, 1, kw - 4, kh - 5); Fill(0xf7f8fa, 1, 2, kw - 2, kh - 7);
            Fill(0xdfe3e9, 2, kh - 7, kw - 4, 2);
            k.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            using var f = new Font("Tahoma", 9, FontStyle.Bold, GraphicsUnit.Pixel);
            void Txt(Color c, int dx, int dy) { using var b = new SolidBrush(c); k.DrawString(label, f, b, 2 + dx, 1 + dy); }
            foreach (var (dx, dy) in new[] { (-2, 0), (2, 0), (0, -2), (0, 2) }) Txt(Color.FromArgb(255, 141, 147, 156), dx, dy);
            foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, 1), (1, -1), (-1, 1) }) Txt(Color.White, dx, dy);
            Txt(Color.FromArgb(255, 232, 33, 43), 0, 0);
        }
        float s = r.Px / kh; var im = g.InterpolationMode; var po = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(bmp, new RectangleF(x, cy - r.Px / 2, kw * s, r.Px)); g.InterpolationMode = im; g.PixelOffsetMode = po;
    }
    /// <summary>The key's picture centred on (cx, cy), px high (for the aura renderer).</summary>
    public static void KeycapCentered(Graphics g, string key, float cx, float cy, float px)
    {
        if (NoKey(key)) return;
        var cap = KeyCaps.Get(key); float w = cap != null ? cap.Width * px / cap.Height : KeyW(KeyLabel(key)) * px / 26f;
        DrawKeycap(g, new Run("keycap", key, Color.White, false, false, px), cx - w / 2, cy);
    }
    private static GraphicsPath Rounded(RectangleF b, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(b.X, b.Y, d, d, 180, 90); p.AddArc(b.Right - d, b.Y, d, d, 270, 90);
        p.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90); p.AddArc(b.X, b.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }

    private static Run Base(OverlayDesign d, string text, float px) => new("text", text, Parse(d.Color, Color.Gold), d.Weight >= 600, d.Italic, Math.Max(6, px), d.TextDx, d.TextDy);
    private static FontStyle Style(Run r) => (r.Bold ? FontStyle.Bold : FontStyle.Regular) | (r.Italic ? FontStyle.Italic : FontStyle.Regular);

    private static void DrawEffect(Graphics g, GraphicsPath path, OverlayDesign d, Run r, float unit)
    {
        float w = Math.Max(0, d.EffectW) * unit; var ec = Parse(d.EffectColor, Color.Black);
        void Stroke(float width, Color c) { if (width <= 0) return; using var p = new Pen(c, width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawPath(p, path); }
        void Offset(int n, Color c) { using var b = new SolidBrush(c); for (int s = n; s >= 1; s--) { using var m = new Matrix(); m.Translate(s * unit, s * unit); using var p2 = (GraphicsPath)path.Clone(); p2.Transform(m); g.FillPath(b, p2); } }
        switch (d.Effect)
        {
            case "outline": Stroke(2 * w, ec); break;
            case "double": Stroke(4 * w, ec); Stroke(2 * w, Color.White); break;
            case "glow":
            case "neon":
                var c = d.Effect == "neon" ? r.Color : ec;
                for (int s = 6; s >= 1; s--) Stroke(2 * w * s, Color.FromArgb(26, c));
                if (d.Effect == "neon") Stroke(Math.Max(1, unit), Color.FromArgb(230, 255, 255, 255));
                break;
            case "shadow": Offset(Math.Max(1, (int)Math.Round(d.EffectW)), Color.FromArgb(204, ec)); Stroke(Math.Max(1, unit), ec); break;
            case "3d": Offset(Math.Max(1, (int)Math.Round(d.EffectW * 1.5)), ec); break;
        }
    }

    public static Color Parse(string? hex, Color fallback)
    {
        if (string.IsNullOrEmpty(hex) || hex[0] != '#' || hex.Length < 7) return fallback;
        try { return Color.FromArgb(Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16)); }
        catch (FormatException) { return fallback; }
    }
}

/// <summary>The game's own buff slot (UI/BuffIcon.img/IconBase, 32 x 32) from the hub, drawn behind every buff picture like the game's buff row.</summary>
internal static class BuffSlot
{
    public static Bitmap? Image { get; private set; } private static bool _loading; private static long _failedAt;
    public static void Load()
    {
        if (Image is not null || _loading || (_failedAt != 0 && Environment.TickCount64 - _failedAt < 15_000)) return; _loading = true;
        _ = Task.Run(async () =>
        {
            try { var bytes = await HubHttp.Client.GetByteArrayAsync("data/sprites/ui/BuffIcon/IconBase/0.png").ConfigureAwait(false); using var ms = new MemoryStream(bytes); using var tmp = System.Drawing.Image.FromStream(ms); Image = new Bitmap(tmp); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ArgumentException) { }
            finally { _loading = false; _failedAt = Image is null ? Environment.TickCount64 : 0; }
        });
    }
}
