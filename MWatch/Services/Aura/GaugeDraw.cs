using System.Drawing;
using System.Globalization;
using MWatch.Services;

namespace MWatch.Aura;

/// <summary>One vitals bar block in the configurable game look (web overlay-vitals-look.mjs and drawGauge of overlay-bar.mjs).</summary>
internal static class GaugeDraw
{
    private const string Font = "statusbar-gauge";
    private static readonly (int X, int Y)[] Edge = [(-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1)];

    /// <summary>Background, gauge, then label / value / percent where the look puts them. False until the pictures are loaded.</summary>
    public static bool Block(Graphics g, RectangleF rf, string stat, double pct, VitalsReading? v, VitalsLook look, bool backdrop, string style = "game", bool blank = false)
    {
        GaugeSprites.Load(); GameFonts.Load(); if (!GaugeSprites.Ready || !GameFonts.Ready) return false;
        string value = PanelRules.GaugeValue(AuraRender.BlockText(stat, pct, v), look), percent = pct.ToString(stat == "exp" ? "0.00" : "0", CultureInfo.InvariantCulture) + "%";
        if (blank) value = percent = "";   // nothing read: the empty gauge without numbers
        int lw = GaugeSprites.LabelWidth(stat); if (lw == 0) return false;
        var runs = value.Length > 0 ? GaugeText.Runs(value, look.Brackets) : []; List<(string Text, bool Head)> pct2 = [(percent, false)];
        GameFont.Load();
        double vw = GaugeText.Width(runs, look, look.ValueTrack), pw = GaugeText.Width(pct2, look, look.PercentTrack), lwt = lw + GaugeSprites.LabelSpacing(stat, look.LabelTrack);
        int k = Math.Max(1, (int)Math.Round(rf.Height / look.Layout(rf.Width, 1, lwt, vw, pw).H));
        var L = look.Layout(rf.Width, k, lwt * k, vw * k, pw * k);
        double ox = rf.X, oy = rf.Y + (rf.Height - L.H) / 2;
        if (L.Panel && backdrop) PanelSkin.Backdrop(g, new RectangleF((float)ox, (float)oy, (float)L.W, (float)L.H), look, k);
        if (look.BoxVitals) PanelSkin.Ops(g, VitalsSkins.Cornered(VitalsSkins.PlateFor(look.Gradient, ox, oy, L.W, L.H, k), look.Corners));   // the section's own frame, wherever the layout puts it
        uint? marks = look.MarkColor.Length == 7 ? 0xFF000000 | uint.Parse(look.MarkColor.AsSpan(1), NumberStyles.HexNumber) : null;
        double gx = ox + L.GaugeX, gy = oy + L.GaugeY, s0 = L.GaugeS;   // the gauge first: label, value and percent may sit inside it
        if (style == "game") { if (!Gauge(g, gx, gy, L.GaugeW, s0, stat, pct, look.Stripes, marks)) return false; }
        else
        {
            PanelSkin.Ops(g, Flat(style, gx, gy, L.GaugeW, L.GaugeH, Math.Clamp(pct, 0, 100) / 100, k, stat));
            double inner = Math.Max(0, L.GaugeW - 2 * s0);
            foreach (var m in PanelLayouts.Stripes(gx, gy, inner, s0, inner * Math.Clamp(pct, 0, 100) / 100, look.Stripes, marks)) SharpScale.Fill(g, PanelSkin.C(m.Argb), new RectangleF((float)m.X, (float)m.Y, (float)m.W, (float)m.H));
        }
        var skin = VitalsSkins.Of(look.Gradient); bool light = skin.Light, boxed = look.BoxVitals && look.Gradient != "off" && skin.LabelBox != 0;
        if (boxed && L.Label is { } nb) PanelSkin.Ops(g, VitalsSkins.Cornered(VitalsSkins.LabelFor(look.Gradient, ox + nb.X, oy + nb.Y, lwt * k * nb.S, VitalsLook.LabelH * k * nb.S, k), look.Corners));
        static bool On(string pos) => pos.StartsWith("inside", StringComparison.Ordinal);
        if (L.Label is { } lb) GaugeSprites.DrawLabelSpaced(g, stat, (float)(ox + lb.X), (float)(oy + lb.Y), (float)(k * lb.S), look.LabelTrack, light && !boxed && !On(look.LabelPos) ? PanelSkin.C(PanelRules.Ink) : null);
        // value and percent: font, colour, brackets, outline, shadow and glow from the look (GaugeText, as web overlay-bar-text.mjs)
        if (L.Value is { } vi) Paint(g, runs, ox + vi.X, oy + vi.Y, k * vi.S, look, true, On(look.ValuePos), light, look.ValueTrack);
        if (L.Percent is { } pi) Paint(g, pct2, ox + pi.X, oy + pi.Y, k * pi.S, look, false, On(look.PercentPos), light, look.PercentTrack);
        return true;
    }

    /// <summary>The extra styles as ops; maple and plain are a flat fill on a dark trough (maple with its tan line), as web drawBar.</summary>
    private static IEnumerable<VitalsSkins.Op> Flat(string style, double x, double y, double w, double h, double f, double unit, string stat)
    {
        if (VitalsSkins.OpStyles.Contains(style)) return VitalsSkins.Bar(style, x, y, w, h, f, unit, stat);
        uint c = stat == "mp" ? 0xFF3F7FE2 : stat == "exp" ? 0xFFE2C13F : 0xFFE2483F; double l = Math.Max(1, Math.Round(unit));
        if (style != "maple") return [new(0xFF141414, x, y, w, h, 0), new(c, x, y, w * f, h, 0)];
        return [new(0xFFD9B98A, x, y, w, h, 0), new(0xFF1B1D1E, x + l, y + l, w - 2 * l, h - 2 * l, 0), new(c, x + l, y + l, (w - 2 * l) * f, h - 2 * l, 0)];
    }

    private static void Paint(Graphics g, List<(string Text, bool Head)> runs, double x, double y, double s, VitalsLook look, bool value, bool inside, bool light, double track)
    {
        string own = value ? look.ValueColor : look.PercentColor; bool ink = light && !inside, edge = look.TextOutline && !ink, pixel = look.TextFont == "pixel";
        double at = x;
        foreach (var (text, head) in runs)
        {
            var c = own.Length == 7 ? ColorTranslator.FromHtml(own) : ink ? PanelSkin.C(value && !head ? PanelRules.InkValue : PanelRules.Ink) : value && !head ? Color.FromArgb(180, 220, 60) : Color.White;
            float fx = (float)at, fy = (float)y, size = (float)(7 * s);
            if (look.TextFont == "bar")
            {
                Color Of(char ch) => own.Length == 7 ? c : value && ch is '[' or ']' ? Color.FromArgb(180, 220, 60) : Color.White;
                if (look.TextGlow) foreach (var (dx, dy) in Edge) GaugeText.DrawBar(g, text, at + dx * s * 1.4, y + dy * s * 1.4, s, _ => Color.FromArgb(28, own.Length == 7 ? c : Color.White), track, false);
                if (look.TextShadow) GaugeText.DrawBar(g, text, at, y + 1.4 * s, s, _ => Color.FromArgb(190, 0, 0, 0), track, false);
                at += GaugeText.DrawBar(g, text, at, y, s, Of, track, look.TextOutline) + (1 + track) * s; continue;
            }
            if (!pixel) { GaugeText.Draw(g, text, fx, fy, size, c, edge, look.TextShadow, look.TextGlow ? c : null, (float)(track * s)); at += GaugeText.Measure(text, size, (float)(track * s)) + (3 + track) * s; continue; }
            if (look.TextGlow) foreach (var (dx, dy) in Edge) GameFonts.Draw(g, text, Font, at + dx * s * 2, y + dy * s * 2, s, Color.FromArgb(45, c), track);
            if (look.TextShadow) GameFonts.Draw(g, text, Font, at, y + 1.4 * s, s, Color.FromArgb(190, 0, 0, 0), track);
            if (edge) foreach (var (dx, dy) in Edge) GameFonts.Draw(g, text, Font, at + dx * s, y + dy * s, s, PanelSkin.C(PanelRules.Edge), track);
            GameFonts.Draw(g, text, Font, at, y, s, c, track);
            at += GameFonts.Measure(text, Font, 1, track).Width * s + (2 + track) * s;
        }
    }

    /// <summary>The gauge alone at (gx, y), width gw, scale s: trough, fill cut at the percentage, the 10 % marks, the 3-slice frame. Height 16 s.</summary>
    private static bool Gauge(Graphics g, double gx, double y, double gw, double s, string stat, double pct, string stripes, uint? marks)
    {
        if (GaugeSprites.Pictures(stat) is not { } p) return false;
        double fh = 16 * s, e = 4 * s, inner = Math.Max(0, gw - 2 * s), f = Math.Clamp(pct, 0, 100) / 100, dst = inner * f; int fw = p.Frame.Width, src = (int)Math.Floor(p.Fill.Width * f + 0.5);
        static RectangleF R(double x, double top, double w, double h) => new((float)x, (float)top, (float)w, (float)h);
        var area = R(gx + s, y + s, inner, 14 * s);
        if (inner > 0) SharpScale.Fill(g, Color.FromArgb(14, 16, 26), area);   // solid base under the game's trough picture
        if (p.Back is { } back) SharpScale.Draw(g, back, area, new Rectangle(0, 1, 1, 14));
        if (src > 0 && dst > 0) SharpScale.Draw(g, p.Fill, R(gx + s, y + s, dst, 14 * s), new Rectangle(0, 0, src, p.Fill.Height));
        foreach (var m in PanelLayouts.Stripes(gx, y, inner, s, dst, stripes, marks)) SharpScale.Fill(g, PanelSkin.C(m.Argb), R(m.X, m.Y, m.W, m.H));
        SharpScale.Draw(g, p.Frame, R(gx, y, e, fh), new Rectangle(0, 0, 4, 16));
        SharpScale.Draw(g, p.Frame, R(gx + e, y, Math.Max(0, gw - 2 * e), fh), new Rectangle(4, 0, fw - 8, 16));
        SharpScale.Draw(g, p.Frame, R(gx + gw - e, y, e, fh), new Rectangle(fw - 4, 0, 4, 16));
        return true;
    }
}
