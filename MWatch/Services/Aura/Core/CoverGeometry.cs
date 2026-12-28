namespace MWatch.Aura;

/// <summary>Where the reader found the EXP number: x, y as fractions of the window, one game px as a fraction of its height, px from the number to the percentage.</summary>
public sealed record CoverAt(double X, double Y, double Unit, int Split, bool Main = false);
/// <summary>The EXP cover element (formulas/overlay-v4.mjs normalizeCover).</summary>
public sealed record CoverSpec(bool Bar, bool Number, bool Percent, string Fill, string Image, bool ExcludeCapture, int Nx, int Ny, CoverAt? At, string Template = "empty");
public sealed record CoverRect(bool Gauge, double X, double Y, double W, double H);

/// <summary>The same numbers as web/overlay-static.mjs coverRects.</summary>
public static class CoverGeometry
{
    public const int GaugeDx = -37, GaugeDy = 12, GaugeW = 117, GaugeH = 16, LineDy = -2, LineH = 11;
    public const int MainDx = -25, MainDy = 11, MainW = 116;   // the newer bottom bar (at.Main)

    public static List<CoverRect> Rects(CoverSpec c, double w, double h)
    {
        var o = new List<CoverRect>(); if (c.At is not { } at) return o;
        double u = at.Unit * h, x0 = at.X * w + c.Nx * u, y0 = at.Y * h + c.Ny * u, right = x0 + ((at.Main ? MainDx + MainW : GaugeDx + GaugeW)) * u, mid = x0 + at.Split * u;
        void Line(double a, double b) => o.Add(new CoverRect(false, a, y0 + LineDy * u, Math.Max(0, b - a), LineH * u));
        if (c.Number && c.Percent) Line(x0 - u, right); else if (c.Number) Line(x0 - u, mid); else if (c.Percent) Line(mid, right);
        if (c.Bar) o.Add(new CoverRect(true, x0 + (at.Main ? MainDx : GaugeDx) * u, y0 + (at.Main ? MainDy : GaugeDy) * u, (at.Main ? MainW : GaugeW) * u, GaugeH * u));
        return o;
    }
}
