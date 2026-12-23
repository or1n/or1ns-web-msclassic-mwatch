using System.Text.Json;

namespace MWatch.Aura;

/// <summary>Pure maths of the game-look panels (no drawing): game bar metrics, info panel rows, buffs row slots and countdown digit pixels. Same as web overlay-bar.mjs, overlay-info.mjs and overlay-buffs-row.mjs.</summary>
public static class PanelLayouts
{
    /// <summary>k = whole-number sprite scale from the box height, pad = panel margin inside the box (2 k). Content is 34 k tall.</summary>
    public static (int K, int Pad) GameBarMetrics(double h) { int k = Math.Max(1, (int)Math.Round(h / 34)); return (k, 2 * k); }

    public sealed record InfoLayout(int W, int H, int Pad, int RowH, int FontPx, int LabelX, int ValueRight, int[] RowY);
    /// <summary>n rows at whole-number scale k in a panel of width w: margin 2 k, row 12 k, font 9 k.</summary>
    public static InfoLayout Info(int n, int w, int k)
    {
        int pad = 2 * k, rowH = 12 * k, c = Math.Max(0, n);
        return new InfoLayout(w, c * rowH + 2 * pad, pad, rowH, 9 * k, pad + 3 * k, w - pad - 3 * k, Enumerable.Range(0, c).Select(i => pad + i * rowH).ToArray());
    }

    public sealed record RowLayout(double W, double H, double Pad, double Gap, int Per, (double X, double Y)[] Slots);
    /// <summary>Buff slots of size s in a panel of width w, wrapping; gap between slots and margin pad (both s/8 when not given) are inside the box.</summary>
    public static RowLayout BuffsRow(int n, double w, double s, double? gap = null, double? pad = null, double boxX = 0, double boxY = 0)
    {
        double g = gap ?? Math.Max(1, Math.Floor(s / 8 + 0.5)), p = pad ?? g;
        double cw = s + 2 * boxX, ch = s + 2 * boxY; int per = Math.Max(1, (int)Math.Floor((w - 2 * p + g) / (cw + g) + 1e-6)), c = Math.Max(0, n), rows = Math.Max(1, (int)Math.Ceiling(c / (double)per));
        return new RowLayout(w, rows * ch + (rows - 1) * g + 2 * p, p, g, per, Enumerable.Range(0, c).Select(i => (p + i % per * (cw + g) + boxX, p + i / per * (ch + g) + boxY)).ToArray());
    }

    public sealed record Mark(uint Argb, double X, double Y, double W, double H);
    /// <summary>The 10 % marks of a gauge at (gx, y), inner width, scale s, filled width, in the look's stripes style (web drawStripes).</summary>
    public static List<Mark> Stripes(double gx, double y, double inner, double s, double filled, string style, uint? colour = null)
    {
        var o = new List<Mark>(); if (style == "none") return o;
        void Add(uint c, double x, double dy, double w, double h) => o.Add(new Mark(colour ?? c, x, y + dy * s, w * s, h * s));
        for (int n = 1; n < 10; n++)
        {
            double sx = gx + s + inner * n / 10;
            if (style == "blocks") { Add(0xFF0E101A, sx - s, 1, 2, 14); continue; }
            if (colour is null && sx - gx - s > filled) break;   // an own colour marks the whole gauge
            if (style == "line") Add(0x73000000, sx, 1, 1, 14);
            else if (style == "notch") { Add(0x99000000, sx, 1, 1, 4); Add(0x99000000, sx, 11, 1, 4); }
            else if (style == "tick") Add(0x8CFFFFFF, sx, 11, 1, 4);
            else { Add(0x1F000000, sx, 1, 1, 14); if (colour is null) Add(0x12FFFFFF, sx + s, 1, 1, 14); }
        }
        return o;
    }

    /// <summary>The shade picture for a buff (web shadeIndex): 0 covers the icon, 15 nothing; null = none.</summary>
    public static int? ShadeIndex(double left, double duration) => double.IsFinite(left) && duration > 0 ? (int)Math.Max(0, Math.Min(15, Math.Floor(16 * left / duration))) : null;
    /// <summary>What the game writes on a buff (web timeShown): whole minutes from 60 s, seconds 59 to 5, nothing in the last 4.</summary>
    public static (bool Seconds, int Value)? TimeShown(double left)
    {
        if (!double.IsFinite(left)) return null; if (left >= 60) return (false, (int)Math.Min(9, Math.Floor(left / 60)));
        int v = (int)Math.Ceiling(left); return v is >= 5 and <= 59 ? (true, v) : null;
    }
    public sealed record Cells(bool Seconds, int[] Digit, int[] Outline);
    public sealed class Digits { public Dictionary<int, int[]> Seconds = new(), Minutes = new(); public int[] SecondsFill = { 220, 211, 59 }; }

    /// <summary>The digit pixels (index y*32+x on the 32 x 32 icon) for a buff with left seconds: 5..59 yellow (the game never draws 4..1), whole minutes 1..9 white from 60 s; null otherwise.</summary>
    public static Cells? TimeCells(double left, Digits? d)
    {
        if (d is null || !double.IsFinite(left)) return null; int[]? cells; bool sec = left < 60;
        if (!sec) d.Minutes.TryGetValue(Math.Min(9, (int)Math.Floor(left / 60)), out cells); else d.Seconds.TryGetValue((int)Math.Ceiling(left), out cells);
        if (cells is null) return null;
        var on = new HashSet<int>(cells); var ring = new HashSet<int>();
        foreach (var c in cells) { int x = c % 32, y = c / 32; for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int nx = x + dx, ny = y + dy; if (nx is >= 0 and < 32 && ny is >= 0 and < 32 && !on.Contains(ny * 32 + nx)) ring.Add(ny * 32 + nx); } }
        return new Cells(sec, cells, ring.ToArray());
    }

    /// <summary>Parses data/game/countdown-digits.json; null on any error.</summary>
    public static Digits? ParseDigits(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json); var r = doc.RootElement; var d = new Digits();
            foreach (var p in r.GetProperty("seconds").EnumerateObject()) d.Seconds[int.Parse(p.Name)] = p.Value.EnumerateArray().Select(e => e.GetInt32()).ToArray();
            foreach (var p in r.GetProperty("minutes").EnumerateObject()) d.Minutes[int.Parse(p.Name)] = p.Value.EnumerateArray().Select(e => e.GetInt32()).ToArray();
            if (r.TryGetProperty("secondsFill", out var f)) d.SecondsFill = f.EnumerateArray().Select(e => e.GetInt32()).ToArray(); return d;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException) { return null; }
    }
}
