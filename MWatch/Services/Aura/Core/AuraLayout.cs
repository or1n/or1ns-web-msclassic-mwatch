using System.Text;

namespace MWatch.Aura;

/// <summary>Pixel boxes of one aura (top-left x, y and size), or Has* false when a part is off. The icon CENTRE is the anchor point.</summary>
public struct AuraBoxes
{
    public double AnchorX, AnchorY, TextPx, IconPx;
    public Box Frame, Icon, Key, Text, Bar, Bounds;
    public bool HasIcon, HasKey, HasText, HasBar;
}

/// <summary>Values for the text template tokens {buff} {key} {hp} {mp} {exp} {map} {perhour} {eta}. A null value leaves the token as it is.</summary>
public sealed class TextValues
{
    public string? Buff, Key, Hp, Mp, Exp, Map, PerHour, Eta;
    public string? Get(string token) => token switch { "buff" => Buff, "key" => Key, "hp" => Hp, "mp" => Mp, "exp" => Exp, "map" => Map, "perhour" => PerHour, "eta" => Eta, _ => null };
}

/// <summary>Port of hub/web/js/aura-layout.mjs layoutAura + adaptStored (stored v3 aura in, pixel boxes out). Shared vectors: formulas/overlay-layout-vectors.json.</summary>
public static class AuraLayout
{
    private static double C(double v, double lo, double hi) => AnchorBox.Clamp(v, lo, hi);
    private static double Pct(double v, double d, double lo = -500, double hi = 500) => C(AnchorBox.Num(v, d), lo, hi);
    private static Box Rect(double cx, double cy, double w, double h) => new(cx - w / 2, cy - h / 2, w, h);

    /// <summary>A stored text size: up to 12 is percent of the screen height, bigger is px at the design height.</summary>
    public static double TextSizePct(double size, double refH = 1080) => AuraDoc.SizePct(AnchorBox.Num(size, 4.75));

    /// <summary>First part of a type that is switched on.</summary>
    public static Part? PartOf(Aura a, string type) { foreach (var p in a.Parts) if (p.On && p.Type == type) return p; return null; }

    /// <summary>Fills the tokens; unknown tokens stay. At most 120 characters of the template are used.</summary>
    public static string Fill(string? template, TextValues? v)
    {
        if (string.IsNullOrEmpty(template)) return "";
        var s = template.Length > 120 ? template[..120] : template;
        if (v is null || s.IndexOf('{') < 0) return s;
        var sb = new StringBuilder(s.Length + 16);
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '{')
            {
                int e = s.IndexOf('}', i + 1);
                if (e > i && v.Get(s[(i + 1)..e]) is { } val) { sb.Append(val); i = e; continue; }
            }
            sb.Append(s[i]);
        }
        return sb.ToString();
    }

    /// <param name="text">the filled text of the text part (see <see cref="Fill"/>)</param>
    /// <param name="measure">text width in px for (text, font px); null guesses 0.55 em per character</param>
    public static AuraBoxes Compute(Aura a, double areaW, double areaH, string text, Func<string, double, double>? measure = null, double refH = 1080)
    {
        double W = Math.Max(1, AnchorBox.Num(areaW, 1)), H = Math.Max(1, AnchorBox.Num(areaH, 1)), L_scale = C(AnchorBox.Num(a.Layout.Scale, 1), 0.2, 8);
        var L = a.Layout; int anchor = L.Anchor;
        double fw = double.IsNaN(L.W) ? 0 : C(L.W / 100 * W, 0, W), fh = double.IsNaN(L.H) ? 0 : C(L.H / 100 * H, 0, H);
        var frame = AnchorBox.BoxFromOffset(anchor, Pct(L.Dx, 0, -200, 200), Pct(L.Dy, 0, -200, 200), fw, fh, W, H);
        var (ax, ay) = AnchorBox.AnchorPoint(frame, anchor);
        var ic = AuraLayout.PartOf(a, "icon"); var ky = PartOf(a, "key"); var tx = PartOf(a, "text"); var br = PartOf(a, "bar");
        double iconPct = ic is null ? 4.5 : !double.IsNaN(ic.W) ? ic.W : Math.Floor(TextSizePct(a.Effects.Size, refH) * 14 + 0.5) / 10;   // auto icon = 1.4 x the text size
        double iconPx = C(iconPct / 100 * H * L_scale, 8, Math.Min(W, H) * 0.6);
        var o = new AuraBoxes { AnchorX = ax, AnchorY = ay, Frame = frame, IconPx = iconPx };
        if (ic is not null) { o.Icon = Rect(ax, ay, iconPx, iconPx); o.HasIcon = true; }
        (double X, double Y) Rel(Part p) => (ax + (Pct(p.Across, 0) + Pct(p.Dx, 0)) / 100 * iconPx, ay + (Pct(p.Down, 0) + Pct(p.Dy, 0)) / 100 * iconPx);
        if (ky is not null)
        {
            var c = Rel(ky);
            o.Key = Rect(c.X, c.Y, C((double.IsNaN(ky.W) ? 60 : ky.W) / 100 * iconPx, 6, W), C((double.IsNaN(ky.H) ? 60 : ky.H) / 100 * iconPx, 6, H)); o.HasKey = true;
        }
        if (tx is not null)
        {
            double px = C(TextSizePct(a.Effects.Size, refH) / 100 * H * L_scale, 6, H);
            double w = !double.IsNaN(tx.W) ? C(tx.W / 100 * iconPx, 4, W) : C(measure is null ? text.Length * px * 0.55 : measure(text, px), 0, W), h = px * 1.2;
            (double X, double Y) c;
            if (tx.ToAura)
            {
                double fwW = fw != 0 ? fw : iconPx, fhH = fh != 0 ? fh : iconPx;
                c = (ax + Pct(tx.Across, 0) / 100 * fwW + Pct(tx.Dx, 0) / 100 * fwW, ay + Pct(tx.Down, 0) / 100 * fhH + Pct(tx.Dy, 0) / 100 * fhH);
            }
            else c = Rel(tx);
            o.Text = new Box(c.X - w * 0.5, c.Y - h / 2, w, h); o.TextPx = px; o.HasText = true;
        }
        if (br is not null)
        {
            var c = Rel(br);
            o.Bar = Rect(c.X, c.Y, C((double.IsNaN(br.W) ? 12 : br.W) / 100 * W, 4, W), C((double.IsNaN(br.H) ? 1.6 : br.H) / 100 * H, 2, H)); o.HasBar = true;
        }
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue; bool any = false;
        void Add(bool has, Box b) { if (!has) return; any = true; x0 = Math.Min(x0, b.X); y0 = Math.Min(y0, b.Y); x1 = Math.Max(x1, b.X + b.W); y1 = Math.Max(y1, b.Y + b.H); }
        Add(o.HasIcon, o.Icon); Add(o.HasKey, o.Key); Add(o.HasText, o.Text); Add(o.HasBar, o.Bar);
        o.Bounds = any ? new Box(x0, y0, x1 - x0, y1 - y0) : new Box(ax, ay, 0, 0);
        return o;
    }
}
