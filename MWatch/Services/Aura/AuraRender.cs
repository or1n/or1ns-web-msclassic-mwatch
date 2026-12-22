using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using MWatch.Services;
using Image = System.Drawing.Image;

namespace MWatch.Aura;

/// <summary>What one aura needs to be drawn this frame.</summary>
public sealed class AuraDraw
{
    public Aura Aura = null!;
    public AuraBoxes Boxes;
    public string Text = "", Key = "";
    public Image? Icon;
    public VitalsReading? Vitals;
    public List<Image?> RowIcons = [];
    public double T;   // seconds since the aura became active
    public double AreaW, AreaH;
}

/// <summary>Draws one aura with GDI+: parts at the boxes of <see cref="AuraLayout"/>, effects and animation as hub/web/overlay-render.mjs and AlertRender.</summary>
internal static class AuraRender
{
    private static readonly Dictionary<string, string> Fonts = new() { ["system"] = "Segoe UI", ["sans"] = "Arial", ["serif"] = "Georgia", ["mono"] = "Consolas", ["maple"] = "Tahoma", ["pixel"] = "Courier New", ["impact"] = "Impact", ["rounded"] = "Trebuchet MS" };

    /// <summary>Padding around the bounds for effects and movement, in px.</summary>
    public static Rectangle Region(AuraDraw d)
    {
        var b = d.Boxes.Bounds; var e = d.Aura.Effects; double em = Math.Max(d.Boxes.TextPx, d.Boxes.IconPx);
        double pad = em * 0.7 + Math.Max(0, e.EffectW) * d.AreaH / 1080 * 14 + 6;
        if (d.Aura.Kind == AuraKind.BuffRow) pad += d.Boxes.IconPx * (Math.Max(1, d.RowIcons.Count) + 1) * 1.3;
        return Rectangle.Intersect(Rectangle.Round(new RectangleF((float)(b.X - pad), (float)(b.Y - pad), (float)(b.W + 2 * pad), (float)(b.H + 2 * pad))), new Rectangle(0, 0, (int)d.AreaW, (int)d.AreaH));
    }

    /// <summary>Draws the aura; returns false when it is fully transparent.</summary>
    public static void Draw(Graphics g, AuraDraw d, Bitmap layer, Rectangle region)
    {
        var e = d.Aura.Effects; var an = AlertRender.Animate(e.Anim, d.T, (float)e.Speed);
        float alpha = (float)Math.Clamp((e.Opacity > 1 ? e.Opacity / 100 : e.Opacity) * an.Alpha, 0, 1);
        if (alpha <= 0.003f) return;
        if (alpha >= 0.995f) { Body(g, d, an); return; }
        // partial opacity: the whole aura is drawn on a layer and blended once (overlapping strokes and fills stay clean)
        using (var lg = Graphics.FromImage(layer)) { lg.Clear(Color.Transparent); lg.TranslateTransform(-region.X, -region.Y); Body(lg, d, an); }
        var st = g.Save(); g.ResetTransform();
        using var ia = new ImageAttributes(); ia.SetColorMatrix(new ColorMatrix { Matrix33 = alpha });
        g.DrawImage(layer, new Rectangle(0, 0, layer.Width, layer.Height), 0, 0, layer.Width, layer.Height, GraphicsUnit.Pixel, ia);
        g.Restore(st);
    }

    private static void Body(Graphics g, AuraDraw d, AlertRender.Anim an)
    {
        var L = d.Boxes; double em = Math.Max(L.TextPx, L.IconPx);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; g.CompositingQuality = CompositingQuality.HighQuality;
        var saved = g.Save();
        g.TranslateTransform((float)(L.AnchorX + an.Dx * em), (float)(L.AnchorY + an.Dy * em)); g.ScaleTransform(an.Scale, an.Scale); g.TranslateTransform((float)-L.AnchorX, (float)-L.AnchorY);
        if (d.Aura.Kind == AuraKind.BuffRow) Row(g, d);
        else if (L.HasIcon) Slot(g, d.Icon, L.Icon, true);
        if (L.HasBar) Bar(g, d);
        if (L.HasText && d.Text.Length > 0) Text(g, d);
        if (L.HasKey && d.Key.Length > 0) AlertRender.KeycapCentered(g, d.Key, (float)(L.Key.X + L.Key.W / 2), (float)(L.Key.Y + L.Key.H / 2), (float)L.Key.H);
        g.Restore(saved);
    }

    private static void Slot(Graphics g, Image? img, Box b, bool placeholder)
    {
        var r = new RectangleF((float)b.X, (float)b.Y, (float)b.W, (float)b.H);
        BuffSlot.Load(); if (BuffSlot.Image is { } slot) SharpScale.Draw(g, slot, r);
        if (img is not null) SharpScale.Draw(g, img, r);
        else if (placeholder) { using var br = new SolidBrush(Color.FromArgb(51, 255, 255, 255)); g.FillRectangle(br, r); }
    }

    /// <summary>"All active buffs" row: icons side by side (growing away from the anchor's edge), wrapping after <c>rows</c> lines for a grid.</summary>
    private static void Row(Graphics g, AuraDraw d)
    {
        var L = d.Boxes; var lay = d.Aura.Layout; int n = d.RowIcons.Count; if (n == 0) return;
        double s = L.IconPx, gap = Math.Max(0, lay.Gap) / 100 * s * 3, fx = AnchorBox.FractionX(lay.Anchor), fy = AnchorBox.FractionY(lay.Anchor);
        int per = lay.Flow == "grid" ? Math.Max(1, (int)Math.Ceiling(n / (double)Math.Max(1, lay.Rows))) : lay.Flow == "column" ? 1 : n;
        double dirX = fx == 1 ? -1 : 1, dirY = fy == 1 ? -1 : 1;
        for (int i = 0; i < n; i++)
        {
            int col = lay.Flow == "column" ? 0 : i % per, row = lay.Flow == "column" ? i : i / per;
            double cx = L.AnchorX + dirX * col * (s + gap), cy = L.AnchorY + dirY * row * (s + gap);
            Slot(g, d.RowIcons[i], new Box(cx - s / 2, cy - s / 2, s, s), true);
        }
    }

    private static void Bar(Graphics g, AuraDraw d)
    {
        var b = d.Boxes.Bar; var part = AuraLayout.PartOf(d.Aura, "bar"); string stat = part?.Stat ?? "hp"; var v = d.Vitals;
        double? pct = stat switch { "hp" => v?.Hp?.Pct, "mp" => v?.Mp?.Pct, "exp" => v?.ExpPct, _ => null };
        string label = stat switch
        {
            "hp" => v?.Hp is { } h ? $"{h.Cur:N0} / {h.Max:N0}" : "--", "mp" => v?.Mp is { } m ? $"{m.Cur:N0} / {m.Max:N0}" : "--", "exp" => v?.ExpPct is { } e ? e.ToString("0.##", CultureInfo.InvariantCulture) + "%" : "--",
            "perhour" => v?.PerHour is { } p ? p.ToString("N0", CultureInfo.InvariantCulture) + "/h" : "--", "eta" => Eta(v?.EtaMs), "gained" => v?.Gained is { } ga ? ga.ToString("N0", CultureInfo.InvariantCulture) : "--",
            _ => v?.Remaining is { } rm ? rm.ToString("N0", CultureInfo.InvariantCulture) : "--",
        };
        var r = new RectangleF((float)b.X, (float)b.Y, (float)b.W, (float)b.H); string style = part?.Style ?? "game";
        if (style == "game" && stat is "hp" or "mp" or "exp" && pct is { } gp && GameBar(g, r, stat, gp, d.Vitals, part?.Look ?? VitalsLook.Game)) return;   // the game's own gauge sprites; plain look until they are loaded
        using (var back = new SolidBrush(Color.FromArgb(style == "plain" ? 140 : 200, 20, 20, 24))) g.FillRectangle(back, r);
        if (pct is { } pc)
        {
            Color c = stat == "hp" ? Color.FromArgb(232, 51, 74) : stat == "mp" ? Color.FromArgb(58, 140, 240) : Color.FromArgb(240, 200, 60);
            var f = new RectangleF(r.X + 1, r.Y + 1, Math.Max(0, (r.Width - 2) * (float)Math.Clamp(pc, 0, 100) / 100f), Math.Max(0, r.Height - 2));
            if (f.Width > 0 && style != "plain") { using var lg = new LinearGradientBrush(f, ControlPaint(c, 1.25f), ControlPaint(c, 0.7f), 90f); g.FillRectangle(lg, f); }
            else if (f.Width > 0) { using var fb = new SolidBrush(c); g.FillRectangle(fb, f); }
        }
        using (var pen = new Pen(style == "maple" ? Color.FromArgb(235, 220, 170) : Color.FromArgb(200, 255, 255, 255), Math.Max(1, (float)(d.AreaH / 1080)))) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
        using var font = new Font("Tahoma", Math.Max(7, r.Height * 0.72f), FontStyle.Bold, GraphicsUnit.Pixel);
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var shadow = new SolidBrush(Color.FromArgb(220, 0, 0, 0));
        g.DrawString(label, font, shadow, new RectangleF(r.X + 1, r.Y + 1, r.Width, r.Height), fmt); g.DrawString(label, font, Brushes.White, r, fmt);
    }

    /// <summary>The status bar look from the game's own pictures (as web overlay-bar.mjs): the dark panel over the whole box, the big HP / MP / EXP word with its small yellow-green value beside it, the gauge (3-slice frame over the fill) below. False until the pictures are loaded.</summary>
    /// <summary>The vitals bar in the configurable game look (as web overlay-vitals-look.mjs): background layers, label / value / percent where the look puts them, the gauge. False until the pictures are loaded.</summary>
    internal static bool GameBar(Graphics g, RectangleF rf, string stat, double pct, VitalsReading? v, VitalsLook look)
    {
        GaugeSprites.Load(); GameFonts.Load(); if (!GaugeSprites.Ready || !GameFonts.Ready) return false;
        string value = BlockText(stat, pct, v), percent = pct.ToString(stat == "exp" ? "0.00" : "0", CultureInfo.InvariantCulture) + "%";
        int lw = GaugeSprites.LabelWidth(stat); if (lw == 0) return false;
        double W(int k, string t) => GameFonts.Measure(t, "statusbar-gauge", k).Width;
        int k = Math.Max(1, (int)Math.Round(rf.Height / look.Layout(rf.Width, 1, lw, W(1, value), W(1, percent)).H)); var L = look.Layout(rf.Width, k, lw * k, W(k, value), W(k, percent));
        float ox = rf.X, oy = rf.Y + (rf.Height - (float)L.H) / 2;
        if (L.Panel) Backdrop(g, new Rectangle((int)ox, (int)Math.Round(oy), (int)Math.Round(L.W), (int)Math.Round(L.H)), look, k);
        if (!DrawGauge(g, (int)Math.Round(ox + L.GaugeX), (int)Math.Round(oy + L.GaugeY), (int)Math.Round(L.GaugeW), L.GaugeS, stat, pct, look.Stripes)) return false;   // first: label, value and percent may sit inside it
        if (L.Label is { } lb) GaugeSprites.DrawLabelAt(g, stat, (int)Math.Round(ox + lb.X), (int)Math.Round(oy + lb.Y), k * lb.S);
        if (L.Value is { } vl) DrawValue(g, value, (int)Math.Round(ox + vl.X), (int)Math.Round(oy + vl.Y), k * vl.S);
        if (L.Percent is { } pc) GameFonts.Draw(g, percent, "statusbar-gauge", (int)Math.Round(ox + pc.X), (int)Math.Round(oy + pc.Y), k * pc.S, Color.White);
        return true;
    }

    /// <summary>The background layers: dark gradient (the game's panel with its light rim, a flat dark gradient without Frame, or a black fade at the top), Frame, Outline.</summary>
    private static void Backdrop(Graphics g, Rectangle r, VitalsLook look, int k)
    {
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        System.Drawing.Drawing2D.GraphicsPath Round(float inset, float rad) { var q = new RectangleF(r.X + inset, r.Y + inset, r.Width - 2 * inset, r.Height - 2 * inset); float d = Math.Min(2 * rad, Math.Min(q.Width, q.Height)); var p = new System.Drawing.Drawing2D.GraphicsPath(); p.AddArc(q.X, q.Y, d, d, 180, 90); p.AddArc(q.Right - d, q.Y, d, d, 270, 90); p.AddArc(q.Right - d, q.Bottom - d, d, d, 0, 90); p.AddArc(q.X, q.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p; }
        if (look.Gradient == "panel")
        {
            if (look.Frame) { g.SmoothingMode = sm; GaugeSprites.DrawPanel(g, new Rectangle(r.X + k, r.Y + k, Math.Max(0, r.Width - 2 * k), Math.Max(0, r.Height - 2 * k)), k); g.SmoothingMode = SmoothingMode.AntiAlias; }
            else { using var lg = new LinearGradientBrush(r, Color.FromArgb(68, 71, 74), Color.FromArgb(30, 32, 34), 90f); using var path = Round(k, 4 * k); g.FillPath(lg, path); }
        }
        else if (look.Gradient == "top") { using var lg = new LinearGradientBrush(r, Color.FromArgb(217, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 90f); g.FillRectangle(lg, r); }
        if (look.Frame && look.Gradient != "panel") { using var lg = new LinearGradientBrush(r, Color.FromArgb(228, 230, 232), Color.FromArgb(140, 144, 148), 90f); using var pen = new Pen(lg, k); using var path = Round(k * 1.5f, 4 * k); g.DrawPath(pen, path); }
        if (look.Outline) { using var pen = new Pen(Color.FromArgb(20, 22, 26), k); using var path = Round(k / 2f, 5 * k); g.DrawPath(pen, path); }
        g.SmoothingMode = sm;
    }

    /// <summary>The small value text: the plain number before the first "[" white, the bracket part green; returns the width drawn.</summary>
    private static int DrawValue(Graphics g, string text, int x, int y, int k)
    {
        int cut = text.IndexOf('['), w = 0; string head = cut > 0 ? text[..cut] : "";
        if (head.Length > 0) { GameFonts.Draw(g, head, "statusbar-gauge", x, y, k, Color.White); w = GameFonts.Measure(head, "statusbar-gauge", k).Width + 2 * k; }
        string tail = cut > 0 ? text[cut..] : text; GameFonts.Draw(g, tail, "statusbar-gauge", x + w, y, k, Color.FromArgb(180, 220, 60)); return w + GameFonts.Measure(tail, "statusbar-gauge", k).Width;
    }

    /// <summary>The gauge alone at (gx, y), width gw, whole-number scale s (as web drawGauge): trough, fill, optional stripe every 10 percent, frame. False until loaded.</summary>
    internal static bool DrawGauge(Graphics g, int gx, int y, int gw, int s, string stat, double pct, bool stripes)
    {
        if (!GaugeSprites.Draw(g, stat, new Rectangle(gx, y, gw, 16 * s), pct)) return false; if (!stripes) return true;
        int inner = Math.Max(0, gw - 2 * s), fillEnd = (int)Math.Round(inner * Math.Clamp(pct, 0, 100) / 100);
        using var dark = new SolidBrush(Color.FromArgb(31, 0, 0, 0)); using var light = new SolidBrush(Color.FromArgb(18, 255, 255, 255));
        for (int n = 1; n < 10; n++) { int sx = (int)Math.Round(inner * n / 10.0); if (sx > fillEnd) break; g.FillRectangle(dark, gx + s + sx, y + s, s, 14 * s); g.FillRectangle(light, gx + s + sx + s, y + s, s, 14 * s); }
        return true;
    }

    /// <summary>The small value text of a gauge: [cur/max] for HP and MP, cur[pct%] for EXP.</summary>
    internal static string BlockText(string stat, double pct, VitalsReading? v)
    {
        string p2 = pct.ToString(stat == "exp" ? "0.00" : "0", CultureInfo.InvariantCulture);
        return stat == "exp" ? (v?.ExpCur is { } ec ? $"{ec:0}[{p2}%]" : $"[{p2}%]") : (stat == "hp" ? v?.Hp : v?.Mp) is { } vb ? $"[{vb.Cur:0}/{vb.Max:0}]" : $"[{p2}%]";
    }

    private static Color ControlPaint(Color c, float k) => Color.FromArgb(c.A, (int)Math.Min(255, c.R * k), (int)Math.Min(255, c.G * k), (int)Math.Min(255, c.B * k));
    private static string Eta(double? ms) { if (ms is not { } m || m <= 0 || !double.IsFinite(m)) return "--"; var t = TimeSpan.FromMilliseconds(m); return t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m" : $"{t.Minutes}m {t.Seconds}s"; }
    public static string EtaText(double? ms) => Eta(ms);

    private static void Text(Graphics g, AuraDraw d)
    {
        var e = d.Aura.Effects; var L = d.Boxes; float px = (float)L.TextPx, unit = (float)(d.AreaH / 1080);
        FontFamily fam; try { fam = e.Font == GameFont.Key ? GameFont.Family() : new FontFamily(Fonts.GetValueOrDefault(e.Font, e.Font)); } catch (ArgumentException) { fam = new FontFamily("Segoe UI"); }
        using var _ = fam;
        var st = (e.Weight >= 600 ? FontStyle.Bold : FontStyle.Regular) | (e.Italic ? FontStyle.Italic : FontStyle.Regular); if (!fam.IsStyleAvailable(st)) st = FontStyle.Regular;
        float emH = fam.GetEmHeight(st), asc = fam.GetCellAscent(st), cy = (float)(L.Text.Y + L.Text.H / 2), cx = (float)(L.Text.X + L.Text.W / 2);
        var fmt = StringFormat.GenericTypographic;
        using var path = new GraphicsPath(); path.AddString(d.Text, fam, (int)st, px, new PointF(0, cy - px / 2 - (asc - emH) / emH * px), fmt);
        var bb = path.GetBounds(); using (var m = new Matrix()) { m.Translate(cx - (bb.X + bb.Width / 2), 0); path.Transform(m); }
        var color = AlertRender.Parse(e.Color, Color.White); var ec = AlertRender.Parse(e.EffectColor, Color.Black); float w = Math.Max(0, (float)e.EffectW) * unit;
        void Stroke(float width, Color c) { if (width <= 0) return; using var p = new Pen(c, width) { LineJoin = LineJoin.Round }; g.DrawPath(p, path); }
        void Offset(int n, Color c) { using var br = new SolidBrush(c); for (int s = n; s >= 1; s--) { using var m = new Matrix(); m.Translate(s * unit, s * unit); using var p2 = (GraphicsPath)path.Clone(); p2.Transform(m); g.FillPath(br, p2); } }
        switch (e.Effect)
        {
            case "outline": Stroke(2 * w, ec); break;
            case "double": Stroke(4 * w, ec); Stroke(2 * w, Color.White); break;
            case "glow": case "neon":
                var c = e.Effect == "neon" ? color : ec;
                for (int s = 6; s >= 1; s--) Stroke(2 * w * s, Color.FromArgb(26, c));
                if (e.Effect == "neon") Stroke(Math.Max(1, unit), Color.FromArgb(230, 255, 255, 255));
                break;
            case "shadow": Offset(Math.Max(1, (int)Math.Round(e.EffectW)), Color.FromArgb(204, ec)); Stroke(Math.Max(1, unit), ec); break;
            case "3d": Offset(Math.Max(1, (int)Math.Round(e.EffectW * 1.5)), ec); break;
        }
        using var fill = new SolidBrush(color); g.FillPath(fill, path);
    }
}
