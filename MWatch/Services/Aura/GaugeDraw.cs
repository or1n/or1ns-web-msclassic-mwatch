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
    public static bool Block(Graphics g, RectangleF rf, string stat, double pct, VitalsReading? v, VitalsLook look, bool backdrop)
    {
        GaugeSprites.Load(); GameFonts.Load(); if (!GaugeSprites.Ready || !GameFonts.Ready) return false;
        string value = PanelRules.GaugeValue(AuraRender.BlockText(stat, pct, v), look), percent = pct.ToString(stat == "exp" ? "0.00" : "0", CultureInfo.InvariantCulture) + "%";
        int lw = GaugeSprites.LabelWidth(stat); if (lw == 0) return false;
        double vw = GameFonts.Measure(value, Font, 1).Width, pw = GameFonts.Measure(percent, Font, 1).Width;
        int k = Math.Max(1, (int)Math.Round(rf.Height / look.Layout(rf.Width, 1, lw, vw, pw).H));
        var L = look.Layout(rf.Width, k, lw * k, vw * k, pw * k);
        double ox = rf.X, oy = rf.Y + (rf.Height - L.H) / 2;
        if (L.Panel && backdrop) PanelSkin.Backdrop(g, new RectangleF((float)ox, (float)oy, (float)L.W, (float)L.H), look, k);
        if (!Gauge(g, ox + L.GaugeX, oy + L.GaugeY, L.GaugeW, L.GaugeS, stat, pct, look.Stripes)) return false;   // first: label, value and percent may sit inside it
        bool light = look.Gradient == "white";
        static bool On(string pos) => pos.StartsWith("inside", StringComparison.Ordinal);
        if (L.Label is { } lb) GaugeSprites.DrawLabelAt(g, stat, (float)(ox + lb.X), (float)(oy + lb.Y), (float)(k * lb.S), light && !On(look.LabelPos) ? PanelSkin.C(PanelRules.Ink) : null);
        // text on the gauge gets a one-game-pixel dark edge in the game's letters: the empty part of the game's gauge is light grey
        void Put(VitalsLook.Item? at, string pos, Action<double, double, double, Color?> paint)
        {
            if (at is null) return;
            double x = ox + at.X, y = oy + at.Y, s = k * at.S;
            if (On(pos)) foreach (var (dx, dy) in Edge) paint(x + dx * s, y + dy * s, s, PanelSkin.C(PanelRules.Edge));
            paint(x, y, s, null);
        }
        bool ink = light && !On(look.ValuePos);
        Put(L.Value, look.ValuePos, (x, y, s, edge) => Value(g, value, x, y, s, edge ?? (ink ? PanelSkin.C(PanelRules.Ink) : Color.White), edge ?? (ink ? PanelSkin.C(PanelRules.InkValue) : Color.FromArgb(180, 220, 60))));
        Put(L.Percent, look.PercentPos, (x, y, s, edge) => GameFonts.Draw(g, percent, Font, x, y, s, edge ?? (light && !On(look.PercentPos) ? PanelSkin.C(PanelRules.Ink) : Color.White)));
        return true;
    }

    /// <summary>A value text: the plain number before the first "[" in the head colour, the bracket part in the value colour.</summary>
    private static void Value(Graphics g, string text, double x, double y, double s, Color head, Color tail)
    {
        int cut = text.IndexOf('['); double w = 0;
        if (cut > 0) { GameFonts.Draw(g, text[..cut], Font, x, y, s, head); w = GameFonts.Measure(text[..cut], Font, 1).Width * s + 2 * s; }
        GameFonts.Draw(g, cut > 0 ? text[cut..] : text, Font, x + w, y, s, tail);
    }

    /// <summary>The gauge alone at (gx, y), width gw, scale s: trough, fill cut at the percentage, the 10 % marks, the 3-slice frame. Height 16 s.</summary>
    private static bool Gauge(Graphics g, double gx, double y, double gw, double s, string stat, double pct, string stripes)
    {
        if (GaugeSprites.Pictures(stat) is not { } p) return false;
        double fh = 16 * s, e = 4 * s, inner = Math.Max(0, gw - 2 * s), f = Math.Clamp(pct, 0, 100) / 100, dst = inner * f; int fw = p.Frame.Width, src = (int)Math.Floor(p.Fill.Width * f + 0.5);
        static RectangleF R(double x, double top, double w, double h) => new((float)x, (float)top, (float)w, (float)h);
        var area = R(gx + s, y + s, inner, 14 * s);
        if (inner > 0) SharpScale.Fill(g, Color.FromArgb(14, 16, 26), area);   // solid base under the game's trough picture
        if (p.Back is { } back) SharpScale.Draw(g, back, area, new Rectangle(0, 1, 1, 14));
        if (src > 0 && dst > 0) SharpScale.Draw(g, p.Fill, R(gx + s, y + s, dst, 14 * s), new Rectangle(0, 0, src, p.Fill.Height));
        foreach (var m in PanelLayouts.Stripes(gx, y, inner, s, dst, stripes)) SharpScale.Fill(g, PanelSkin.C(m.Argb), R(m.X, m.Y, m.W, m.H));
        SharpScale.Draw(g, p.Frame, R(gx, y, e, fh), new Rectangle(0, 0, 4, 16));
        SharpScale.Draw(g, p.Frame, R(gx + e, y, Math.Max(0, gw - 2 * e), fh), new Rectangle(4, 0, fw - 8, 16));
        SharpScale.Draw(g, p.Frame, R(gx + gw - e, y, e, fh), new Rectangle(fw - 4, 0, 4, 16));
        return true;
    }
}
