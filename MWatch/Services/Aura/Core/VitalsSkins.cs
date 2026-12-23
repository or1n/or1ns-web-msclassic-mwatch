namespace MWatch.Aura;

/// <summary>Backgrounds (skins) and extra bar styles of the Vitals panel: port of maple-watch formulas/vitals-skins.mjs, checked against vitals-skin-vectors.json. Colours 0xAARRGGBB.</summary>
public static class VitalsSkins
{
    /// <summary>Stops top to bottom; Rim null = the grey gradient rim of the game's status bar; Light = needs dark ink.</summary>
    public sealed record Plate(uint Edge, uint Fill, uint Hi, uint Lo, double R);
    public sealed record Skin(uint[] Stops, uint? Rim, uint Outline, bool Light, string Pattern = "", uint Ink = 0, uint TopStrip = 0, uint Foot = 0, Plate? Plate = null, uint LabelBox = 0, uint Spine = 0);

    public static readonly Dictionary<string, Skin> All = new()
    {
        ["panel"] = new([0xFF53585C, 0xFF383C3F, 0xFF232628], null, 0xFF14161A, false),
        ["top"] = new([0xFF000000, 0xFF2A2D30, 0xFF46494D], null, 0xFF14161A, false),
        ["white"] = new([0xFFD8E0E4, 0xFFEAF1F5, 0xFFEAF1F5, 0xFFDEE6EC], 0xFFFFFFFF, 0xFF6B7275, true),
        ["window"] = new([0xFF5A92C6, 0xFF3F78B0, 0xFF2C5680], 0xFFE6F2FF, 0xFF14324F, false),
        ["minimap"] = new([0xFF45557E, 0xFF2F3C61, 0xFF222C4A], 0xFFA9C0DE, 0xFF101528, false),
        ["wood"] = new([0xFF8A5A32, 0xFF6A4022, 0xFF4A2A14], 0xFFD9A56A, 0xFF2A1608, false),
        ["parchment"] = new([0xFFF6EED6, 0xFFEFE3C0, 0xFFE3D2A6], 0xFFFFF8E6, 0xFF8A6A3A, true),
        ["lime"] = new([0xFF6F9620, 0xFF557812, 0xFF3F5A0B], 0xFFE3F58A, 0xFF263805, false),
        ["rose"] = new([0xFFB84E76, 0xFF93365A, 0xFF6C2441], 0xFFFFC9DA, 0xFF3A0F20, false),
        ["dusk"] = new([0xFF2A1830, 0xFF170D1C, 0xFF0A0610], 0xFFB478D0, 0xFF000000, false),
        ["inventory"] = new([0xFFF7F8FA, 0xFFEEF0F3, 0xFFE6E9EE], 0xFFFFFFFF, 0xFF5B7799, true, Foot: 0xFF9DB0C8, Plate: new(0xFFC9C5B8, 0xFFE4E1D8, 0xFFD2CEC2, 0xFFF4F2EC, 3)),
        ["equip"] = new([0xFFFBFCFE, 0xFFF0F3F8, 0xFFE6EBF2], 0xFFFFFFFF, 0xFF5B7799, true, TopStrip: 0xFFB0282E, Foot: 0xFF9DB0C8, Plate: new(0xFFA9C0DA, 0xFFFFFFFF, 0xFFFFFFFF, 0xFFD3E0EE, 3)),
        ["stats"] = new([0xFFFFFFFF, 0xFFF7F7F4, 0xFFEEEEE8], 0xFFFFFFFF, 0xFF5B7799, true, Foot: 0xFF9DB0C8, Plate: new(0xFFD3D0C4, 0xFFE4E2D8, 0xFFEEECE4, 0xFFD3D0C4, 2), LabelBox: 0xFF4F7FB5),
        ["options"] = new([0xFFFBFBFC, 0xFFF1F2F4, 0xFFE7E9EE], 0xFFFFFFFF, 0xFF6B7F9E, true, TopStrip: 0xFFCC4F84, Foot: 0xFF9DB0C8, Plate: new(0xFFD6D3C8, 0xFFE6E4DA, 0xFFF0EEE6, 0xFFD6D3C8, 2), LabelBox: 0xFFCC4F84),
        ["keyboard"] = new([0xFF1C1C1E, 0xFF121214, 0xFF0A0A0B], 0xFF8A8A8A, 0xFF000000, false, Plate: new(0xFF000000, 0xFF3A3A40, 0xFF62626A, 0xFF202024, 4)),
        ["shop"] = new([0xFF1F4680, 0xFF1A3A6B, 0xFF132C54], 0xFFCFD8E8, 0xFF0A1730, false, TopStrip: 0xFFE0B53C, Foot: 0xFFE0B53C),
        ["notice"] = new([0xFF4F93C4, 0xFF3F82B4, 0xFF346F9C], 0xFFFFFFFF, 0xFF23516F, false, Foot: 0xFFD8DDE2),
        ["special"] = new([0xFF9B76D2, 0xFF8A64C4, 0xFF7450AC], 0xFFD9CCF2, 0xFF3F2A68, false),
        ["beauty"] = new([0xFFF7E3CC, 0xFFF3DCC4, 0xFFECD0B4], 0xFFFFF1E2, 0xFFC9763A, true, Plate: new(0xFFD9A877, 0xFFF9EAD9, 0xFFFFFFFF, 0xFFE8CBAC, 4)),
        ["scroll"] = new([0xFFF6DFA8, 0xFFEDC983, 0xFFE0B25F], 0xFFA86A25, 0xFF5A3312, true, "studs", Ink: 0xFF1B3FA8),
        ["book"] = new([0xFFFDF8E8, 0xFFF7EFD8, 0xFFECDFBD], 0xFFC79A4A, 0xFF5A3312, true, Plate: new(0xFFE2D2A4, 0xFFFFFDF2, 0xFFFFFDF2, 0xFFE6D5A8, 1), Spine: 0xFFC2A86A),
        ["sticky"] = new([0xFFFFF3A8, 0xFFFFE98A, 0xFFF7DA62], 0xFFC98A1E, 0xFF6E4A0C, true),
        ["tooltip"] = new([0xFFE2E2E4, 0xFFD3D3D6, 0xFFC6C6CA], 0xFFFFFFFF, 0xFF77777D, true),
        ["wooden"] = new([0xFFC98A45, 0xFFA86A2E, 0xFF874F1C], 0xFFF0C27E, 0xFF3D2008, false, Plate: new(0xFF3D2008, 0xFF9A5E28, 0xFFD99A55, 0xFF6E3E12, 2)),
    };
    /// <summary>The skin of a background choice; "off" and unknown values use the dark panel.</summary>
    public static Skin Of(string gradient) => All.GetValueOrDefault(gradient) ?? All["panel"];

    public static readonly string[] OpStyles = ["party", "boss", "gloss", "cells", "capsule", "slots", "scroll", "bevel", "neon", "stat", "knob"];
    public sealed record Op(uint Argb, double X, double Y, double W, double H, double R);

    /// <summary>The decorations of a skin inside the rect (the rim stays clear), unit k (web decoOps).</summary>
    public static List<Op> Deco(string gradient, double rx, double ry, double rw, double rh, double k)
    {
        var o = new List<Op>(); if (gradient == "off" || !All.TryGetValue(gradient, out var skin)) return o;
        double x0 = rx + 2 * k, y0 = ry + 2 * k, x1 = rx + rw - 2 * k, y1 = ry + rh - 2 * k;
        void Add(uint c, double x, double y, double w, double h, double r = 0) { double cw = Math.Min(w, x1 - x), ch = Math.Min(h, y1 - y); if (cw > 0 && ch > 0) o.Add(new Op(c, x, y, cw, ch, r)); }
        if (skin.Pattern == "studs") foreach (var x in new[] { x0 + k, x1 - 5 * k }) foreach (var y in new[] { y0 + k, y1 - 5 * k }) Add(skin.Ink, x, y, 4 * k, 4 * k, 2 * k);
        if (skin.TopStrip != 0) Add(skin.TopStrip, x0, y0, x1 - x0, 2 * k);
        if (skin.Foot != 0) Add(skin.Foot, x0, y1 - 3 * k, x1 - x0, 3 * k);
        return o;
    }

    /// <summary>The same ops with square corners when the look asks for them (web cornered).</summary>
    public static List<Op> Cornered(List<Op> ops, string corners) => corners == "square" ? [.. ops.Select(o => o with { R = 0 })] : ops;
    /// <summary>The frame behind one section (web plateOps).</summary>
    public static List<Op> PlateFor(string gradient, double x, double y, double w, double h, double k)
    {
        var o = new List<Op>(); if (gradient == "off" || !All.TryGetValue(gradient, out var s) || s.Plate is not { } p || !(w > 4 * k && h > 3 * k)) return o;
        o.Add(new Op(p.Edge, x, y, w, h, p.R * k)); o.Add(new Op(p.Fill, x + k, y + k, w - 2 * k, h - 2 * k, Math.Max(0, p.R - 1) * k));
        o.Add(new Op(p.Hi, x + 2 * k, y + k, w - 4 * k, k, 0)); o.Add(new Op(p.Lo, x + 2 * k, y + h - 2 * k, w - 4 * k, k, 0));
        return o;
    }
    /// <summary>The box behind a name (web labelOps).</summary>
    public static List<Op> LabelFor(string gradient, double x, double y, double w, double h, double k) =>
        gradient != "off" && All.TryGetValue(gradient, out var s) && s.LabelBox != 0 ? [new Op(s.LabelBox, x - 2 * k, y, w + 4 * k, h, 2 * k)] : [];
    /// <summary>One line in each gap between detail columns (web spineOps).</summary>
    public static List<Op> SpineFor(string gradient, IReadOnlyList<(double X, double Y, double W, double H)> cells, double k)
    {
        var o = new List<Op>(); if (!All.TryGetValue(gradient, out var s) || s.Spine == 0) return o;
        var cols = cells.Select(c => c.X).Distinct().Order().ToArray();
        for (int i = 1; i < cols.Length; i++)
        {
            var left = cells.Where(c => c.X == cols[i - 1]).ToArray(); double mid = (left[0].X + left[0].W + cols[i]) / 2, y0 = left.Min(c => c.Y), y1 = left.Max(c => c.Y + c.H);
            o.Add(new Op(s.Spine, mid - k / 2, y0, k, y1 - y0, 0));
        }
        return o;
    }

    private static uint Shade(uint c, double k)
    {
        uint Part(int shift) => (uint)Math.Min(255, Math.Floor(((c >> shift) & 255) * k)) << shift;
        return (c & 0xFF000000) | Part(16) | Part(8) | Part(0);
    }

    /// <summary>The rectangles of one bar in the box at fraction f, unit s (one game pixel), back to front.</summary>
    public static List<Op> Bar(string style, double bx, double by, double bw, double bh, double f, double s, string stat)
    {
        uint c = stat == "mp" ? 0xFF3F7FE2 : stat == "exp" ? 0xFFE2C13F : 0xFFE2483F;
        var o = new List<Op>(); double fr = Math.Clamp(double.IsFinite(f) ? f : 1, 0, 1);
        void Add(uint colour, double ax, double ay, double aw, double ah, double r = 0) { if (aw > 0 && ah > 0) o.Add(new Op(colour, ax, ay, aw, ah, r)); }
        void Inset(uint colour, int n, double r = 0) => Add(colour, bx + n * s, by + n * s, bw - 2 * n * s, bh - 2 * n * s, r);
        double x = bx + 2 * s, y = by + 2 * s, w = Math.Max(0, bw - 4 * s), h = Math.Max(0, bh - 4 * s), fw = w * fr;
        if (style == "party") { Inset(0xFFF0F0F0, 0); Inset(0xFF101010, 1); Inset(0xFF2B2B2B, 2); Add(c, x, y, fw, h); Add(0x59FFFFFF, x, y, fw, h / 3); }
        else if (style == "boss") { Inset(0xFF9AA0A8, 0); Inset(0xFF0A0008, 1); Add(Shade(c, 1.35), x, y, fw, h / 3); Add(c, x, y + h / 3, fw, h / 3); Add(Shade(c, 0.6), x, y + 2 * h / 3, fw, h / 3); }
        else if (style == "gloss") { Inset(0xFF14161A, 0, 3 * s); Inset(0xFF2B2F33, 1, 2 * s); double g = bh - 2 * s, gw = (bw - 2 * s) * fr; Add(c, bx + s, by + s, gw, g, 2 * s); Add(0x4DFFFFFF, bx + 2 * s, by + 2 * s, gw - 2 * s, g / 2 - s, s); Add(0x40000000, bx + 2 * s, by + bh - 2 * s, gw - 2 * s, s); }
        else if (style == "capsule") { Inset(0xFFFFFFFF, 0, bh / 2); Inset(0xFFCFE4F5, 1, bh / 2 - s); Inset(0xFF35566E, 2, bh / 2 - 2 * s); double cw = fr > 0 ? Math.Max(Math.Min(h, w), fw) : 0; Add(c, x, y, cw, h, h / 2); Add(0x66FFFFFF, x + h / 4, y + s / 2, cw - h / 2, h / 4, h / 8); }
        else if (style == "cells")
        {
            Inset(0xFF101216, 0);
            double inner = bw - 2 * s; int n = inner >= 59 * s ? 20 : 10; double cw = (inner - (n - 1) * s) / n, ch = bh - 2 * s, amount = fr * n;
            for (int i = 0; i < n; i++)
            {
                double cx = bx + s + i * (cw + s), part = Math.Clamp(amount - i, 0, 1);
                Add(0xFF2A2E33, cx, by + s, cw, ch); Add(c, cx, by + s, cw * part, ch); Add(0x40FFFFFF, cx, by + s, cw * part, ch / 4);
            }
        }
        else if (style == "slots")
        {
            int n = bw >= 90 * s ? 10 : 5; double cw = (bw - (n - 1) * s) / n, amount = fr * n;
            for (int i = 0; i < n; i++)
            {
                double cx = bx + i * (cw + s), part = Math.Clamp(amount - i, 0, 1);
                Add(0xFFFFFFFF, cx, by, cw, bh, 3 * s); Add(0xFF5A6A85, cx + s, by + s, cw - 2 * s, bh - 2 * s, 2 * s); Add(c, cx + s, by + s, (cw - 2 * s) * part, bh - 2 * s, 2 * s); Add(0x40FFFFFF, cx + 2 * s, by + 2 * s, (cw - 4 * s) * part, bh / 4, s);
            }
        }
        else if (style == "scroll") { Inset(0xFF8A5A1E, 0, 2 * s); Inset(0xFFF3D9A0, 1, s); Add(c, x, y, fw, h); Add(0x59FFFFFF, x, y, fw, h / 4); foreach (var cx in new[] { bx, bx + bw - 3 * s }) { Add(0xFF1B3FA8, cx, by, 3 * s, bh, s); Add(0x80FFFFFF, cx + s, by + s, s, bh / 3); } }
        else if (style == "bevel") { Inset(0xFF14161A, 0); Inset(0xFFC9CED6, 1); Add(0xFF8B929E, bx + s, by + s, bw - 2 * s, 2 * s); double w2 = (bw - 2 * s) * fr, h2 = bh - 2 * s; Add(Shade(c, 1.4), bx + s, by + s, w2, h2); Add(Shade(c, 0.6), bx + 3 * s, by + 3 * s, w2 - 2 * s, h2 - 2 * s); Add(c, bx + 3 * s, by + 3 * s, w2 - 4 * s, h2 - 4 * s); }
        else if (style == "neon") { Inset(0xFF07080D, 0, 4 * s); Inset((c & 0x00FFFFFF) | 0x30000000, 2, 3 * s); double nw = (bw - 4 * s) * fr; Add((c & 0x00FFFFFF) | 0x60000000, bx + s, by + 2 * s, nw + 2 * s * (fr > 0 ? 1 : 0), bh - 4 * s, 3 * s); Add(c, bx + 2 * s, by + 4 * s, nw, bh - 8 * s, 2 * s); Add(0xB0FFFFFF, bx + 3 * s, by + bh / 2 - s / 2, nw - 2 * s, s); }
        else if (style == "stat") { Inset(0xFF9AA7B8, 0); Inset(0xFFE1DFD5, 1); double sw = (bw - 2 * s) * fr; Add(c, bx + s, by + s, sw, bh - 2 * s); Add(Shade(c, 0.7), bx + s, by + bh - 3 * s, sw, 2 * s); Add(0x50FFFFFF, bx + s, by + s, sw, 2 * s); }
        else if (style == "knob") { double th = Math.Max(2 * s, bh / 3), ty = by + (bh - th) / 2; Add(0xFF14161A, bx, ty - s, bw, th + 2 * s, th); Add(0xFF4A515C, bx + s, ty, bw - 2 * s, th, th / 2); Add(c, bx + s, ty, (bw - 2 * s) * fr, th, th / 2); double d = Math.Min(bh, bw), kx = bx + Math.Max(0, Math.Min(bw - d, bw * fr - d / 2)); Add(0xFFFFFFFF, kx, by + (bh - d) / 2, d, d, d / 2); Add(c, kx + 3 * s, by + (bh - d) / 2 + 3 * s, d - 6 * s, d - 6 * s, d / 2); }
        return o;
    }
}
