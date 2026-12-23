namespace MWatch.Aura;

/// <summary>The solid vitals panel's maths and colours (same rules as hub/web/overlay-panel.mjs and overlay-info.mjs), sizes in game px. Pure.</summary>
public static class PanelRules
{
    public const double Pad = 4, SectionGap = 3, MinSideW = 96, MinW = 376, RowH = 16, FontPx = 11, ColGap = 10, MinCell = 112;
    // every panel colour is fully opaque (0xAARRGGBB)
    public static readonly uint[] PanelStops = [0xFF53585C, 0xFF383C3F, 0xFF232628], TopStops = [0xFF000000, 0xFF2A2D30, 0xFF46494D], FrameStops = [0xFFE4E6E8, 0xFF8C9094];
    public const uint Outline = 0xFF14161A, Plate = 0xFF14161A, RowLine = 0xFF2C2E30, Label = 0xFFE6E6E6, Value = 0xFFFFD23C, Shadow = 0xFF000000, Trough = 0xFF141418, Edge = 0xFF14161A, BuffRim = 0xFFC0C4C8;

    // the white UI (gradient "white"): the white-grey of the game's bottom bar and the dark inks readable on it (web overlay-bar.mjs WHITE)
    public static readonly uint[] WhiteStops = [0xFFD8E0E4, 0xFFEAF1F5, 0xFFEAF1F5, 0xFFDEE6EC];
    public const uint WhiteRim = 0xFFFFFFFF, WhiteOutline = 0xFF6B7275, WhiteRowLine = 0xFFB5C2CB, Ink = 0xFF2A3138, InkValue = 0xFF1D4E89, WhiteShadow = 0xFFFFFFFF;
    /// <summary>A word-picture pixel is part of a letter when it is light; the dark edge around it is dropped when the word is re-inked.</summary>
    public static bool IsLetterPixel(int r, int g, int b) => 0.3 * r + 0.59 * g + 0.11 * b >= 140;

    /// <summary>u: whole number at full size, fractional only below 1.</summary>
    public static double Scale(double H, double scale = 1) { double s = H / 1080 * scale; return s >= 1 ? Math.Floor(s + 0.25) : s; }

    public static int ColumnsFor(int n, double w, double gap = ColGap)
    {
        int cols = n <= 0 ? 0 : n <= 3 ? n : n == 4 ? 2 : 3;
        while (cols > 1 && (w - (cols - 1) * gap) / cols < MinCell) cols--;
        return cols;
    }

    public sealed record Cell(int Row, double X, double Y, double W, double H);
    public sealed record Grid(double W, double H, int Cols, Cell[] Cells);
    /// <summary>n detail cells row by row, then the map across the full width. Cell.Row is the index into the rows (n for the map).</summary>
    public static Grid LayoutGrid(int n, bool map, double w, double rowPad = 0, double colPad = ColGap, double padY = 0)
    {
        int cols = ColumnsFor(n, w, colPad); double cw = cols > 0 ? (w - (cols - 1) * colPad) / cols : 0, rh = RowH + rowPad + 2 * padY; int lines = cols > 0 ? (int)Math.Ceiling(n / (double)cols) : 0;
        var cells = new List<Cell>(); for (int i = 0; i < n && cols > 0; i++) cells.Add(new Cell(i, i % cols * (cw + colPad), i / cols * rh, cw, rh));
        if (map) cells.Add(new Cell(n, 0, lines * rh, w, rh));
        return new Grid(w, (lines + (map ? 1 : 0)) * rh, cols, [.. cells]);
    }

    public sealed record Block(int Stat, double X, double Y, double W, double H);
    public sealed record Panel(double W, double H, Block[] Blocks, Grid? Grid, double GridY);
    public static Panel Layout(double w, double avail, VitalsLook look, int stats, int rows, bool map, string order)
    {
        double inner = Math.Max(0, w - 2 * Pad), bh = stats > 0 ? look.Layout(inner, 1, 1, 1, 1).H : 0;
        var g = LayoutGrid(rows, map, inner, look.RowPad, look.ColPad, look.CellPadY); double stacked = stats * bh + Math.Max(0, stats - 1) * look.Gap;
        bool side = stats > 1 && stacked + (g.H > 0 ? g.H + look.SectionGap : 0) + 2 * Pad > avail && (inner - (stats - 1) * 2 * look.Gap) / stats >= MinSideW;
        double barsH = stats > 0 ? side ? bh : stacked : 0, bw = side ? (inner - (stats - 1) * 2 * look.Gap) / stats : inner, barsY = 0, gridY = 0, y = Pad; bool any = false;
        foreach (var bars in order == "details-first" ? new[] { false, true } : [true, false])
        {
            double h = bars ? barsH : g.H; if (h <= 0) continue;
            if (any) y += look.SectionGap;
            if (bars) barsY = y; else gridY = y;
            y += h; any = true;
        }
        var blocks = Enumerable.Range(0, stats).Select(i => new Block(i, Pad + (side ? i * (bw + 2 * look.Gap) : 0), barsY + (side ? 0 : i * (bh + look.Gap)), bw, bh)).ToArray();
        return new Panel(w, y + Pad, blocks, g.H > 0 ? g : null, gridY);
    }

    /// <summary>Panel centred on the union box, kept on screen; lower half grows upward (bottom aligned), else downward. extra = room the glued buffs row needs on that side.</summary>
    public static (double Left, double Top) Place(double[] b, double pw, double ph, double W, double H, double extra = 0, bool above = true)
    {
        double top = Math.Max(0, b[1] + b[3] / 2 > H / 2 ? b[1] + b[3] - ph : b[1]);
        if (above) top = Math.Max(top, extra); else if (top + ph + extra > H) top = Math.Max(0, H - ph - extra);
        return (Math.Max(0, Math.Min(W - pw, b[0] + (b[2] - pw) / 2)), top);
    }

    /// <summary>Width of n slots of size s in one line; gap and pad default to s / 8.</summary>
    public static double BuffsWidth(int n, double s, double? gap = null, double? pad = null)
    {
        double g = gap ?? Math.Max(1, Math.Floor(s / 8 + 0.5)); return n * s + Math.Max(0, n - 1) * g + 2 * (pad ?? g);
    }

    /// <summary>The panel's buffs row in screen px: icon size, spacing, padding, width and height (web buffsRow).</summary>
    public sealed record BuffSize(double S, double Gap, double Pad, double W, double H, double BoxX = 0, double BoxY = 0, double Unit = 1);
    public static BuffSize Buffs(VitalsLook look, double u, int count)
    {
        double s = Math.Max(8, 32 * look.BuffSize * u), gap = look.BuffGap * u, pad = look.BuffPad * u;
        double bx = look.BoxBuffs ? look.BuffPadX * u : 0, by = look.BoxBuffs ? look.BuffPadY * u : 0;
        return new BuffSize(s, gap, pad, BuffsWidth(count, s, gap, pad) + 2 * bx * Math.Max(0, count), s + 2 * by + 2 * pad, bx, by, u);
    }

    /// <summary>The buffs row glued to the drawn panel (left, top, pw, ph): centred on it, above or below, kept on the screen sideways.</summary>
    public static (double X, double Y) GluedBuffs(BuffSize r, double left, double top, double pw, double ph, bool above, double W, double H, string align = "center", double? gap = null) =>
        (Math.Round(Math.Max(0, Math.Min(W - r.W, align == "left" ? left : align == "right" ? left + pw - r.W : left + (pw - r.W) / 2))), Math.Round(above ? top - (gap ?? 0.01 * H) - r.H : top + ph + (gap ?? 0.01 * H)));

    /// <summary>With the percent shown beside it, a value drops its own percent: EXP "1372[0.18%]" becomes "[1372]", a bare percent becomes nothing.</summary>
    public static string GaugeValue(string value, VitalsLook look)
    {
        if (look.PercentPos == "hidden" || value.Contains('/')) return value;
        int at = value.IndexOf('['); return at > 0 ? $"[{value[..at]}]" : "";
    }
}
