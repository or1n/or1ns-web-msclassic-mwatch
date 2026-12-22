using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using MWatch.Services;
using Image = System.Drawing.Image;

namespace MWatch.Aura;

/// <summary>What one element needs to be drawn this frame (boxes are absolute px of the game window, from <see cref="ElementLayout"/>).</summary>
internal sealed class ElementDraw
{
    public Element El = null!;
    public PlacedElement Placed = null!;
    public AnimState Anim;
    public TextValues Vals = new();
    public string Key = "";
    public Image? Icon;
    public VitalsReading? Vitals;
    public (string Label, string Value)[] Rows = [];
    public List<(Image? Img, double Left)> Buffs = [];
    public double AreaH;
    /// <summary>Box of the panel's own buffs row (buffsAttach alone), or null.</summary>
    public double[]? Alone;
}

/// <summary>
/// Draws one v4 element: parts at the boxes of the layout, then the element-wide effects (glow, outline, opacity) and the animation. The game-look pieces
/// (gauges, info panel, buffs row, game font) are drawn by AuraRender, AuraInfo, AuraBuffsRow and GameFont; this file only places them.
/// </summary>
internal static class ElementRender
{
    private static readonly Dictionary<string, string> Fonts = new() { ["system"] = "Segoe UI", ["sans"] = "Arial", ["serif"] = "Georgia", ["mono"] = "Consolas", ["maple"] = "Tahoma", ["pixel"] = "Courier New", ["impact"] = "Impact", ["rounded"] = "Trebuchet MS" };
    private static readonly string[] AllBars = ["hp", "mp", "exp"];

    /// <summary>The pixel area an element may touch: its box plus room for movement, scaling and effects.</summary>
    public static Rectangle Region(ElementDraw d, int areaW, int areaH)
    {
        var b = d.Placed.Box; double pad = 0.12 * Math.Max(b[2], b[3]) + 0.03 * areaH + (d.El.Fx.GlowOn ? 0.03 * areaH * (0.5 + d.El.Fx.GlowStrength / 100) : 0) + (d.El.Fx.OutlineOn ? d.El.Fx.OutlineWidth * areaH / 1080 : 0);
        return Rectangle.Intersect(Rectangle.Round(new RectangleF((float)(b[0] - pad), (float)(b[1] - pad), (float)(b[2] + 2 * pad), (float)(b[3] + 2 * pad))), new Rectangle(0, 0, areaW, areaH));
    }

    public static void Draw(Graphics g, ElementDraw d, Bitmap layer, Rectangle region)
    {
        var fx = d.El.Fx; float alpha = (float)Math.Clamp(fx.Opacity * d.Anim.Alpha, 0, 1);
        if (alpha <= 0.003f) return;
        bool needLayer = fx.GlowOn || fx.OutlineOn || alpha < 0.995f;
        if (!needLayer) { Body(g, d); return; }
        using (var lg = Graphics.FromImage(layer)) { lg.Clear(Color.Transparent); lg.TranslateTransform(-region.X, -region.Y); Body(lg, d); }
        var dest = new Rectangle(region.X, region.Y, layer.Width, layer.Height);
        if (fx.GlowOn)
        {
            double rad = 0.004 * d.AreaH * (1 + fx.GlowStrength / 25); float a = (float)(0.22 * (0.4 + fx.GlowStrength / 100));
            using var ia = Tint(AlertRender.Parse(fx.GlowColor, Color.Gold), a);
            for (int ring = 3; ring >= 1; ring--) for (int k = 0; k < 8; k++) { double ang = k * Math.PI / 4, r = rad * ring / 3; Blit(g, layer, dest, (int)Math.Round(Math.Cos(ang) * r), (int)Math.Round(Math.Sin(ang) * r), ia); }
        }
        if (fx.OutlineOn)
        {
            double w = Math.Max(1, fx.OutlineWidth * d.AreaH / 1080); using var ia = Tint(AlertRender.Parse(fx.OutlineColor, Color.Black), 1f);
            for (int k = 0; k < 8; k++) { double ang = k * Math.PI / 4; Blit(g, layer, dest, (int)Math.Round(Math.Cos(ang) * w), (int)Math.Round(Math.Sin(ang) * w), ia); }
        }
        using var plain = new ImageAttributes(); plain.SetColorMatrix(new ColorMatrix { Matrix33 = alpha });
        Blit(g, layer, dest, 0, 0, plain);
    }

    private static void Blit(Graphics g, Bitmap layer, Rectangle dest, int dx, int dy, ImageAttributes ia) =>
        g.DrawImage(layer, new Rectangle(dest.X + dx, dest.Y + dy, dest.Width, dest.Height), 0, 0, layer.Width, layer.Height, GraphicsUnit.Pixel, ia);

    /// <summary>The picture's own alpha kept, every colour replaced by <paramref name="c"/> (a silhouette for glow and outline).</summary>
    private static ImageAttributes Tint(Color c, float alpha)
    {
        var m = new ColorMatrix(new[] { new float[] { 0, 0, 0, 0, 0 }, [0, 0, 0, 0, 0], [0, 0, 0, 0, 0], [0, 0, 0, alpha, 0], [c.R / 255f, c.G / 255f, c.B / 255f, 0, 1] });
        var ia = new ImageAttributes(); ia.SetColorMatrix(m); return ia;
    }

    private static void Body(Graphics g, ElementDraw d)
    {
        var b = d.Placed.Box; float cx = (float)(b[0] + b[2] / 2), cy = (float)(b[1] + b[3] / 2);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; g.CompositingQuality = CompositingQuality.HighQuality;
        var saved = g.Save();
        g.TranslateTransform(cx + (float)d.Anim.Dx, cy + (float)d.Anim.Dy); g.ScaleTransform((float)d.Anim.Scale, (float)d.Anim.Scale); g.TranslateTransform(-cx, -cy);
        var P = d.Placed.Parts; var p = d.El.Parts;
        if (d.El.IsAlert) Alert(g, d, P, p); else Panel(g, d, P);
        g.Restore(saved);
    }

    private static RectangleF R(double[] b) => new((float)b[0], (float)b[1], (float)b[2], (float)b[3]);

    private static void Alert(Graphics g, ElementDraw d, IReadOnlyDictionary<string, double[]> P, Parts p)
    {
        if (P.TryGetValue("icon", out var ib)) Slot(g, d.Icon, R(ib), p.Icon?.Border ?? "none", (float)(p.Icon?.Opacity ?? 1));
        if (P.TryGetValue("bar", out var bb) && p.Bar is { } bar) GameBar(g, R(bb), bar.Stat, d, bar.Style, bar.Look ?? d.El.Look);
        if (P.TryGetValue("text", out var tb) && p.Text is { } tx) { string s = AuraLayout.Fill(tx.Str, d.Vals); if (s.Length > 0) Text(g, s, tb, tx, d.AreaH * tx.Size / 100 * d.El.Scale); }
        if (P.TryGetValue("key", out var kb) && p.Key is { } ky && d.Key.Length > 0) Key(g, d.Key, kb, ky, d.AreaH * (p.Text?.Size ?? 4) / 100 * d.El.Scale);
    }

    private static void Panel(Graphics g, ElementDraw d, IReadOnlyDictionary<string, double[]> P)
    {
        var el = d.El; var sh = el.Show!; var look = el.Look;
        if (P.TryGetValue("bar", out var bb))
        {
            var stats = new List<string>(); if (sh.Hp) stats.Add("hp"); if (sh.Mp) stats.Add("mp"); if (sh.Exp) stats.Add("exp"); string style = el.Parts.Bar?.Style ?? "game";
            double h = bb[3] / (stats.Count + (stats.Count - 1) * 0.25), step = h * 1.25;
            for (int i = 0; i < stats.Count; i++) GameBar(g, new RectangleF((float)bb[0], (float)(bb[1] + i * step), (float)bb[2], (float)h), stats[i], d, style, el.Parts.Bar?.Look ?? look);
        }
        if (P.TryGetValue("text", out var ib) && d.Rows.Length > 0)
        {
            double px = d.AreaH * (el.Parts.Text?.Size ?? 4) / 100 * el.Scale; int k = Math.Max(1, (int)Math.Round(px / 9));
            AuraInfo.Draw(g, (int)Math.Round(ib[0]), (int)Math.Round(ib[1]), (int)Math.Round(ib[2]), d.Rows, k, el.InfoLabels);
        }
        var rb = P.TryGetValue("buffs", out var pb) ? pb : d.Alone;
        if (rb is not null && d.Buffs.Count > 0)
            AuraBuffsRow.Draw(g, (int)Math.Round(rb[0]), (int)Math.Round(rb[1]), (int)Math.Round(rb[2]), d.Buffs, Math.Max(8, (int)Math.Round(rb[3])), !sh.AnyBesidesBuffs);
    }

    private static void Slot(Graphics g, Image? img, RectangleF r, string border, float opacity)
    {
        if (border == "buff-frame") { BuffSlot.Load(); if (BuffSlot.Image is { } slot) SharpScale.Draw(g, slot, r); }
        if (img is not null) { if (opacity >= 0.995f) SharpScale.Draw(g, img, r); else { using var ia = new ImageAttributes(); ia.SetColorMatrix(new ColorMatrix { Matrix33 = opacity }); g.DrawImage(img, Rectangle.Round(r), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia); } }
        else { using var br = new SolidBrush(Color.FromArgb(51, 255, 255, 255)); g.FillRectangle(br, r); }
        if (border == "thin") { using var pen = new Pen(Color.FromArgb(220, 255, 255, 255), 1); g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height); }
    }

    private static void Key(Graphics g, string key, double[] b, PartKey k, double textPx)
    {
        float cx = (float)(b[0] + b[2] / 2), cy = (float)(b[1] + b[3] / 2);
        if (k.Style == "keycap") { AlertRender.KeycapCentered(g, key, cx, cy, (float)b[3]); return; }
        string s = k.Style == "bracket" ? "[" + AlertRender.KeyLabel(key) + "]" : AlertRender.KeyLabel(key);
        DrawString(g, s, new RectangleF((float)b[0] - 40, (float)b[1], (float)b[2] + 80, (float)b[3]), (float)Math.Max(6, b[3] * 0.8), "system", 700, AlertRender.Parse(k.Color, Color.White), "outline", Color.Black, 1);
    }

    private static void Text(Graphics g, string s, double[] b, PartText t, double px)
    {
        int col = t.At % 3;   // text sits outside the icon point: right column = left edge at the point (left aligned), left column = right aligned, middle = centred
        var rect = new RectangleF((float)b[0] - 2000, (float)b[1], (float)b[2] + 4000, (float)b[3]);
        float anchorX = col == 2 ? (float)b[0] : col == 0 ? (float)(b[0] + b[2]) : (float)(b[0] + b[2] / 2);
        DrawString(g, s, new RectangleF(anchorX - 2000, rect.Y, 4000, rect.Height), (float)Math.Max(6, px), t.Font, t.Weight, AlertRender.Parse(t.Color, Color.White), t.Edge, AlertRender.Parse(t.EdgeColor, Color.Black), col == 2 ? 0 : col == 0 ? 2 : 1);
    }

    /// <summary>Text as a path with an optional outline or shadow; align 0 left, 1 centre, 2 right inside <paramref name="box"/>.</summary>
    private static void DrawString(Graphics g, string s, RectangleF box, float px, string font, int weight, Color color, string edge, Color edgeColor, int align)
    {
        FontFamily fam; try { fam = font == "maple-game" ? GameFont.Family() : new FontFamily(Fonts.GetValueOrDefault(font, "Segoe UI")); } catch (ArgumentException) { fam = new FontFamily("Segoe UI"); }
        var st = weight >= 600 ? FontStyle.Bold : FontStyle.Regular; if (!fam.IsStyleAvailable(st)) st = FontStyle.Regular;
        float emH = fam.GetEmHeight(st), asc = fam.GetCellAscent(st), cy = box.Y + box.Height / 2;
        using var path = new GraphicsPath(); path.AddString(s, fam, (int)st, px, new PointF(0, cy - px / 2 - (asc - emH) / emH * px), StringFormat.GenericTypographic);
        var bb = path.GetBounds(); float x = align == 0 ? box.X + box.Width / 2 : align == 2 ? box.X + box.Width / 2 - bb.Width : box.X + box.Width / 2 - bb.Width / 2;
        using (var m = new Matrix()) { m.Translate(x - bb.X, 0); path.Transform(m); }
        float w = Math.Max(1, px * 0.06f);
        if (edge == "outline") { using var pen = new Pen(edgeColor, w * 2) { LineJoin = LineJoin.Round }; g.DrawPath(pen, path); }
        else if (edge == "shadow") { using var m = new Matrix(); m.Translate(w * 1.5f, w * 1.5f); using var p2 = (GraphicsPath)path.Clone(); p2.Transform(m); using var sb = new SolidBrush(Color.FromArgb(200, edgeColor)); g.FillPath(sb, p2); }
        using var fill = new SolidBrush(color); g.FillPath(fill, path);
    }

    /// <summary>One gauge in a box: the game's own look (as AuraRender's status bar) when its pictures are loaded and the style is "game", else a plain gauge.</summary>
    private static void GameBar(Graphics g, RectangleF rf, string stat, ElementDraw d, string style, VitalsLook? look = null)
    {
        var v = d.Vitals;
        double? pct = stat switch { "hp" => v?.Hp?.Pct, "mp" => v?.Mp?.Pct, "exp" => v?.ExpPct, _ => null };
        if (style == "game" && pct is { } gp && AuraRender.GameBar(g, rf, stat, gp, v, look ?? VitalsLook.Game)) return;
        using (var back = new SolidBrush(Color.FromArgb(style == "plain" ? 140 : 200, 20, 20, 24))) g.FillRectangle(back, rf);
        if (pct is { } pc)
        {
            Color c = stat == "hp" ? Color.FromArgb(232, 51, 74) : stat == "mp" ? Color.FromArgb(58, 140, 240) : Color.FromArgb(240, 200, 60);
            var f = new RectangleF(rf.X + 1, rf.Y + 1, Math.Max(0, (rf.Width - 2) * (float)Math.Clamp(pc, 0, 100) / 100f), Math.Max(0, rf.Height - 2));
            using var fb = new SolidBrush(c); if (f.Width > 0) g.FillRectangle(fb, f);
        }
        using var pen = new Pen(Color.FromArgb(200, 255, 255, 255), Math.Max(1, (float)(d.AreaH / 1080))); g.DrawRectangle(pen, rf.X, rf.Y, rf.Width, rf.Height);
        string label = pct is { } q ? q.ToString("0", CultureInfo.InvariantCulture) + "%" : "--";
        DrawString(g, label, rf, Math.Max(7, rf.Height * 0.7f), "maple", 700, Color.White, "outline", Color.Black, 1);
    }
}

internal static class ElementRenderText
{
    public static string Eta(double? ms) => AuraRender.EtaText(ms);
}
