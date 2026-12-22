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

    public sealed record RowLayout(int W, int H, int Pad, int Gap, int Per, (int X, int Y)[] Slots);
    /// <summary>Buff slots of size s with gap s/8 in a panel of width w, wrapping; the panel margin (= gap) is inside the box.</summary>
    public static RowLayout BuffsRow(int n, int w, int s)
    {
        int gap = Math.Max(1, (int)Math.Round(s / 8.0)), pad = gap, per = Math.Max(1, (w - 2 * pad + gap) / (s + gap)), c = Math.Max(0, n), rows = Math.Max(1, (int)Math.Ceiling(c / (double)per));
        return new RowLayout(w, rows * s + (rows - 1) * gap + 2 * pad, pad, gap, per, Enumerable.Range(0, c).Select(i => (pad + i % per * (s + gap), pad + i / per * (s + gap))).ToArray());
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
