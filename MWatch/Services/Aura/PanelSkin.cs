using System.Drawing;
using System.Drawing.Drawing2D;

namespace MWatch.Aura;

/// <summary>The one solid backdrop of the vitals panel, the buffs row and a gauge block (as web drawBackdrop): gradient, frame, outline, all alpha 255.</summary>
internal static class PanelSkin
{
    public static Color C(uint argb) => Color.FromArgb(unchecked((int)argb));

    private static GraphicsPath Round(RectangleF r, float inset, float rad)
    {
        var q = new RectangleF(r.X + inset, r.Y + inset, r.Width - 2 * inset, r.Height - 2 * inset); float d = Math.Max(0.1f, Math.Min(2 * rad, Math.Min(q.Width, q.Height)));
        var p = new GraphicsPath(); p.AddArc(q.X, q.Y, d, d, 180, 90); p.AddArc(q.Right - d, q.Y, d, d, 270, 90); p.AddArc(q.Right - d, q.Bottom - d, d, d, 0, 90); p.AddArc(q.X, q.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }

    private static LinearGradientBrush Vertical(RectangleF r, uint[] stops)
    {
        var b = new LinearGradientBrush(new PointF(r.X, r.Y - 0.5f), new PointF(r.X, r.Bottom + 0.5f), C(stops[0]), C(stops[^1]));
        b.InterpolationColors = new ColorBlend { Colors = [.. stops.Select(C)], Positions = [.. Enumerable.Range(0, stops.Length).Select(i => i / (float)(stops.Length - 1))] };
        return b;
    }

    /// <summary>The solid panel behind the buffs row (web drawPanel): the dark (or white) gradient, a flat light rim, one dark outline.</summary>
    public static void BuffsBack(Graphics g, RectangleF r, string gradient, float k)
    {
        if (r.Width <= 3 * k || r.Height <= 3 * k) return;
        string id = gradient is "top" or "off" ? "panel" : gradient; var skin = VitalsSkins.Of(id);
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var br = Vertical(r, skin.Stops)) { using var p = Round(r, k, 4 * k); g.FillPath(br, p); }
        Ops(g, VitalsSkins.Deco(id, r.X, r.Y, r.Width, r.Height, k));
        using (var pen = new Pen(C(skin.Rim ?? PanelRules.BuffRim), k)) { using var p = Round(r, k * 1.5f, 4 * k); g.DrawPath(pen, p); }
        using (var pen = new Pen(C(skin.Outline), k)) { using var p = Round(r, k / 2, 5 * k); g.DrawPath(pen, p); }
        g.SmoothingMode = sm;
    }

    /// <summary>One of the extra bar styles (VitalsSkins.OpStyles), with rounded corners where the op asks for them.</summary>
    public static void Ops(Graphics g, IEnumerable<VitalsSkins.Op> ops)
    {
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var o in ops)
        {
            using var br = new SolidBrush(C(o.Argb)); var r = new RectangleF((float)o.X, (float)o.Y, (float)o.W, (float)o.H);
            if (o.R > 0) { using var p = Round(r, 0, (float)Math.Min(o.R, Math.Min(o.W, o.H) / 2)); g.FillPath(br, p); } else g.FillRectangle(br, r);
        }
        g.SmoothingMode = sm;
    }

    public static void Backdrop(Graphics g, RectangleF r, VitalsLook look, float k)
    {
        if (r.Width <= 2 * k || r.Height <= 2 * k) return;
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias; var skin = VitalsSkins.Of(look.Gradient);
        if (look.Gradient != "off") { using (var br = Vertical(r, skin.Stops)) { using var p = Round(r, k, 4 * k); g.FillPath(br, p); } Ops(g, VitalsSkins.Deco(look.Gradient, r.X, r.Y, r.Width, r.Height, k)); g.SmoothingMode = SmoothingMode.AntiAlias; }
        if (look.Frame) { using var br = skin.Rim is { } rim ? (Brush)new SolidBrush(C(rim)) : Vertical(r, PanelRules.FrameStops); using var pen = new Pen(br, k); using var p = Round(r, k * 1.5f, 4 * k); g.DrawPath(pen, p); }
        if (look.Outline) { using var pen = new Pen(C(skin.Outline), k); using var p = Round(r, k / 2, 5 * k); g.DrawPath(pen, p); }
        g.SmoothingMode = sm;
    }
}
