namespace MWatch.Aura;

/// <summary>Backgrounds (skins) and extra bar styles of the Vitals panel: port of maple-watch formulas/vitals-skins.mjs, checked against vitals-skin-vectors.json. Colours 0xAARRGGBB.</summary>
public static class VitalsSkins
{
    /// <summary>Stops top to bottom; Rim null = the grey gradient rim of the game's status bar; Light = needs dark ink.</summary>
    public sealed record Skin(uint[] Stops, uint? Rim, uint Outline, bool Light);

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
    };
    /// <summary>The skin of a background choice; "off" and unknown values use the dark panel.</summary>
    public static Skin Of(string gradient) => All.GetValueOrDefault(gradient) ?? All["panel"];

    public static readonly string[] OpStyles = ["party", "boss", "gloss", "cells", "capsule"];
    public sealed record Op(uint Argb, double X, double Y, double W, double H, double R);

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
        return o;
    }
}
