namespace MWatch.Aura;

/// <summary>A box in any unit (px or percent): top-left corner and size.</summary>
public readonly record struct Box(double X, double Y, double W, double H);

/// <summary>
/// The 3x3 anchor model (port of shared/js/anchor-box.mjs, the only place the anchor maths lives on the web side; the shared vectors in
/// formulas/overlay-layout-vectors.json keep both in step). The anchor point is the corner, edge middle or centre of a box that stays fixed on resize.
/// </summary>
public static class AnchorBox
{
    public static readonly string[] Names = ["top-left", "top-center", "top-right", "middle-left", "center", "middle-right", "bottom-left", "bottom-center", "bottom-right"];

    /// <summary>Index 0..8 of an anchor name; the stored name "middle-center" and the short names (tl, tr, bl, br) work; unknown is top-left.</summary>
    public static int Index(string? a) => a switch
    {
        "middle-center" => 4, "tl" => 0, "tr" => 2, "bl" => 6, "br" => 8,
        _ => Math.Max(0, Array.IndexOf(Names, a)),
    };

    public static double Num(double v, double d) => double.IsFinite(v) ? v : d;
    public static double Clamp(double v, double lo, double hi) => Math.Max(lo, Math.Min(hi, v));
    public static double FractionX(int i) => i % 3 / 2.0;
    public static double FractionY(int i) => i / 3 / 2.0;

    public static (double X, double Y) AnchorPoint(Box b, int i) => (b.X + b.W * FractionX(i), b.Y + b.H * FractionY(i));

    /// <summary>Resize so the anchor point stays where it is, clamped to the bounds and a minimum size.</summary>
    public static Box ResizeFromAnchor(Box b, int i, double newW, double newH, double bw, double bh, double min = 0)
    {
        double fx = FractionX(i), fy = FractionY(i);
        var (px, py) = AnchorPoint(b, i);
        double maxW = fx == 0 ? bw - px : fx == 1 ? px : 2 * Math.Min(px, bw - px);
        double maxH = fy == 0 ? bh - py : fy == 1 ? py : 2 * Math.Min(py, bh - py);
        double w = Clamp(Num(newW, b.W), Math.Min(min, maxW), Math.Max(maxW, 0)), h = Clamp(Num(newH, b.H), Math.Min(min, maxH), Math.Max(maxH, 0));
        return new Box(px - w * fx, py - h * fy, w, h);
    }

    /// <summary>Offset of the box's anchor point from the same point of the bounds, in percent of the bounds.</summary>
    public static (double Dx, double Dy) OffsetFromAnchor(Box b, int i, double bw, double bh)
    {
        var (px, py) = AnchorPoint(b, i);
        return ((px - bw * FractionX(i)) / bw * 100, (py - bh * FractionY(i)) / bh * 100);
    }

    /// <summary>The inverse: the box of size w x h whose anchor point is at the bounds' anchor point plus the offset (percent of the bounds).</summary>
    public static Box BoxFromOffset(int i, double dx, double dy, double w, double h, double bw, double bh)
    {
        double fx = FractionX(i), fy = FractionY(i);
        return new Box(bw * fx + dx * bw / 100 - w * fx, bh * fy + dy * bh / 100 - h * fy, w, h);
    }

    public static Box MoveToPoint(Box b, int i, double px, double py, double bw, double bh)
    {
        double fx = FractionX(i), fy = FractionY(i);
        return b with { X = Clamp(px - b.W * fx, 0, Math.Max(0, bw - b.W)), Y = Clamp(py - b.H * fy, 0, Math.Max(0, bh - b.H)) };
    }
}
