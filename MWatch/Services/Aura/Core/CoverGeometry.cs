namespace MWatch.Aura;

/// <summary>Where the reader found the EXP number: x, y as fractions of the window, one game px as a fraction of its height, px from the number to the percentage.</summary>
public sealed record CoverAt(double X, double Y, double Unit, int Split, bool Main = false);
/// <summary>The EXP cover element (formulas/overlay-v4.mjs normalizeCover).</summary>
public sealed record CoverSpec(bool Bar, bool Number, bool Percent, string Fill, string Image, bool ExcludeCapture, int Nx, int Ny, CoverAt? At, string Template = "empty");
/// <summary>Row: the status bar row the rect starts on (for the panel colours).</summary>
public sealed record CoverRect(bool Gauge, double X, double Y, double W, double H, int Row = 0);

/// <summary>The same numbers as web/overlay-static.mjs coverRects.</summary>
public static class CoverGeometry
{
    // posNumberExp (470,45), ExpGauge (444,55) to (561,71) of UI/StatusBar.img; the second font's glyph cell starts 1 px left and up (at.Main)
    public const int GaugeDx = -26, GaugeDy = 10, GaugeW = 117, GaugeH = 16, NumberRow = 45, LineDy = -2, LineH = 11;
    public const int MainDx = -25, MainDy = 11, MainRow = 44;

    public static List<CoverRect> Rects(CoverSpec c, double w, double h)
    {
        var o = new List<CoverRect>(); if (c.At is not { } at) return o;
        double u = at.Unit * h, x0 = at.X * w + c.Nx * u, y0 = at.Y * h + c.Ny * u, edge = x0 + ((at.Main ? MainDx : GaugeDx) + GaugeW) * u, mid = x0 + at.Split * u;
        int dx = at.Main ? MainDx : GaugeDx, dy = at.Main ? MainDy : GaugeDy, row = at.Main ? MainRow : NumberRow;
        double right = Math.Max(edge, Math.Min(edge + 8 * u, mid + (at.Main ? 50 : 42) * u));
        void Line(double a, double b) => o.Add(new CoverRect(false, a, y0 + LineDy * u, Math.Max(0, b - a), LineH * u, row + LineDy));
        if (c.Number && c.Percent) Line(x0 - u, right); else if (c.Number) Line(x0 - u, mid); else if (c.Percent) Line(mid, right);
        if (c.Bar) o.Add(new CoverRect(true, x0 + dx * u, y0 + dy * u, GaugeW * u, GaugeH * u, row + dy));
        return o;
    }
}
