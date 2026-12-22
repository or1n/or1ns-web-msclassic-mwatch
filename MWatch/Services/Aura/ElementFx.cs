using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using MWatch.Services;

namespace MWatch.Aura;

/// <summary>Element-wide glow, outline and opacity over the drawn layer (web overlay-element.mjs: canvas shadow blur in two glow passes plus the normal one).</summary>
internal static class ElementFx
{
    /// <summary>The canvas shadowBlur of a glow: strength / 100 x max(3 % of the height, half the icon height, 30 px).</summary>
    public static double GlowBlur(ElementDraw d)
    {
        double icon = d.Placed.Parts.TryGetValue("icon", out var ib) ? ib[3] : d.AreaH * (d.El.Parts.Icon?.Size ?? 4) / 100 * d.El.Scale;
        return GlowMaths.Blur(d.El.Fx.GlowStrength, d.AreaH, icon);
    }

    public static void Compose(Graphics g, ElementDraw d, Bitmap layer, Rectangle region, float alpha)
    {
        var fx = d.El.Fx; var dest = new Rectangle(region.X, region.Y, layer.Width, layer.Height);
        using var plain = new ImageAttributes(); plain.SetColorMatrix(new ColorMatrix { Matrix33 = alpha });
        if (!fx.GlowOn && !fx.OutlineOn) { Blit(g, layer, dest, 0, 0, plain); return; }
        // only the element's own area is composed and blurred
        var own = ElementRender.Region(d, region.Right, region.Bottom); own.Offset(-region.X, -region.Y); own.Intersect(new Rectangle(0, 0, layer.Width, layer.Height));
        if (own.Width <= 0 || own.Height <= 0) return;
        using var pic = new Bitmap(own.Width, own.Height, PixelFormat.Format32bppPArgb);
        using (var pg = Graphics.FromImage(pic))
        {
            var at = new Rectangle(-own.X, -own.Y, layer.Width, layer.Height);
            if (fx.OutlineOn)
            {
                double w = Math.Max(1, fx.OutlineWidth * d.AreaH / 1080); int n = Math.Max(8, (int)Math.Ceiling(w * 4)); using var ia = Tint(AlertRender.Parse(fx.OutlineColor, Color.Black));
                for (int k = 0; k < n; k++) { double a = k * 2 * Math.PI / n; Blit(pg, layer, at, (int)Math.Round(Math.Cos(a) * w), (int)Math.Round(Math.Sin(a) * w), ia); }
            }
            Blit(pg, layer, at, 0, 0, null);
        }
        var box = new Rectangle(region.X + own.X, region.Y + own.Y, own.Width, own.Height);
        double blur = fx.GlowOn ? GlowBlur(d) : 0;
        if (blur <= 0) { Blit(g, pic, box, 0, 0, plain); return; }
        using var glow = Shadow(pic, AlertRender.Parse(fx.GlowColor, Color.Gold), blur / 2);
        for (int pass = 0; pass < 3; pass++) { Blit(g, glow, box, 0, 0, plain); Blit(g, pic, box, 0, 0, plain); }
    }

    private static void Blit(Graphics g, Bitmap src, Rectangle dest, int dx, int dy, ImageAttributes? ia) =>
        g.DrawImage(src, new Rectangle(dest.X + dx, dest.Y + dy, dest.Width, dest.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);

    /// <summary>The picture's own alpha kept, every colour replaced by <paramref name="c"/> (a silhouette for the outline).</summary>
    private static ImageAttributes Tint(Color c)
    {
        var m = new ColorMatrix(new[] { new float[] { 0, 0, 0, 0, 0 }, [0, 0, 0, 0, 0], [0, 0, 0, 0, 0], [0, 0, 0, 1, 0], [c.R / 255f, c.G / 255f, c.B / 255f, 0, 1] });
        var ia = new ImageAttributes(); ia.SetColorMatrix(m); return ia;
    }

    /// <summary>The blurred silhouette of the picture in the colour c.</summary>
    private static Bitmap Shadow(Bitmap src, Color c, double sigma)
    {
        int w = src.Width, h = src.Height; var rect = new Rectangle(0, 0, w, h); var px = new int[w * h]; var alpha = new byte[w * h];
        var data = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); Marshal.Copy(data.Scan0, px, 0, px.Length); src.UnlockBits(data);
        for (int i = 0; i < px.Length; i++) alpha[i] = (byte)(px[i] >>> 24);
        GlowMaths.Gaussian(alpha, w, h, sigma);
        for (int i = 0; i < px.Length; i++) px[i] = alpha[i] << 24 | c.R << 16 | c.G << 8 | c.B;
        var o = new Bitmap(w, h, PixelFormat.Format32bppArgb); var od = o.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb); Marshal.Copy(px, 0, od.Scan0, px.Length); o.UnlockBits(od); return o;
    }
}
