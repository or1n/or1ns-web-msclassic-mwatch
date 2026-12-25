using Image = System.Drawing.Image;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MWatch.Services;

/// <summary>GDI+ pictures are shared by the three overlay threads and may not be used by two at once: each draws its frame under this lock.</summary>
internal static class DrawLock { public static readonly object Gate = new(); }

/// <summary>
/// One way every overlay draws game pictures (icons, key caps, gauge parts, number glyphs) at ANY scale, sharp.
/// A whole-number factor is drawn with nearest-neighbour: hard pixels, like the game. Any other factor (133 %, 351 %) is drawn "sharp-bilinear":
/// the picture is first enlarged to the next whole number with nearest-neighbour, then brought down to the exact size with a smooth filter,
/// so every source pixel stays a clean block and only the block edges are blended. Rectangles snap to device pixels. Same rule as web overlay-pixel.mjs.
/// </summary>
internal static class SharpScale
{
    private static readonly Dictionary<(Image, Rectangle, int, int), Bitmap> Cache = new();
    private const int MaxUp = 8, MaxKept = 200;

    private static bool Whole(double r) => Math.Abs(r - Math.Round(r)) < 0.01;
    private static double Round(double v) => Math.Floor(v + 0.5);

    /// <summary>The rect moved onto whole device pixels (never thinner than one), in the context's own units; also the device pixels per unit. Rotated transforms: unchanged.</summary>
    public static RectangleF Snap(Graphics g, RectangleF r, out float a, out float d)
    {
        using var m = g.Transform; var t = m.Elements; a = d = 1;
        if (t[1] != 0 || t[2] != 0 || t[0] <= 0 || t[3] <= 0) return r;
        a = t[0]; d = t[3]; double e = t[4], f = t[5], x0 = Round(a * r.X + e), y0 = Round(d * r.Y + f);
        double x1 = r.Width > 0 ? Math.Max(x0 + 1, Round(a * (r.X + r.Width) + e)) : x0, y1 = r.Height > 0 ? Math.Max(y0 + 1, Round(d * (r.Y + r.Height) + f)) : y0;
        return new RectangleF((float)((x0 - e) / a), (float)((y0 - f) / d), (float)((x1 - x0) / a), (float)((y1 - y0) / d));
    }

    /// <summary>A solid rectangle on whole device pixels.</summary>
    public static void Fill(Graphics g, Color c, RectangleF r)
    {
        var po = g.PixelOffsetMode; g.PixelOffsetMode = PixelOffsetMode.Half;
        using var b = new SolidBrush(c); g.FillRectangle(b, Snap(g, r, out _, out _)); g.PixelOffsetMode = po;
    }

    public static void Draw(Graphics g, Image src, RectangleF dest, Rectangle srcRect)
    {
        if (srcRect.Width <= 0 || srcRect.Height <= 0 || dest.Width <= 0 || dest.Height <= 0) return;
        var q = Snap(g, dest, out var a, out var d);
        double rx = q.Width * a / srcRect.Width, ry = q.Height * d / srcRect.Height;
        bool big = !(Whole(rx) && Whole(ry)) && (rx > 1 || ry > 1);
        var oi = g.InterpolationMode; var po = g.PixelOffsetMode;
        try
        {
            g.PixelOffsetMode = PixelOffsetMode.Half;
            PointF[] to = [new(q.X, q.Y), new(q.Right, q.Y), new(q.X, q.Bottom)];
            using var ia = new System.Drawing.Imaging.ImageAttributes(); ia.SetWrapMode(WrapMode.TileFlipXY);
            if (big)
            {
                var up = Enlarged(src, srcRect, Math.Clamp((int)Math.Ceiling(rx - 0.001), 1, MaxUp), Math.Clamp((int)Math.Ceiling(ry - 0.001), 1, MaxUp));
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(up, to, new Rectangle(0, 0, up.Width, up.Height), GraphicsUnit.Pixel, ia);
            }
            else
            {
                g.InterpolationMode = rx < 0.999 && ry < 0.999 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
                g.DrawImage(src, to, srcRect, GraphicsUnit.Pixel, ia);
            }
        }
        finally { g.InterpolationMode = oi; g.PixelOffsetMode = po; }
    }

    public static void Draw(Graphics g, Image src, RectangleF dest) => Draw(g, src, dest, new Rectangle(0, 0, src.Width, src.Height));

    private static Bitmap Enlarged(Image src, Rectangle r, int kx, int ky)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue((src, r, kx, ky), out var hit)) return hit;
            if (Cache.Count >= MaxKept) { foreach (var b in Cache.Values) b.Dispose(); Cache.Clear(); }
            var bmp = new Bitmap(r.Width * kx, r.Height * ky, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var gg = Graphics.FromImage(bmp))
            {
                gg.InterpolationMode = InterpolationMode.NearestNeighbor; gg.PixelOffsetMode = PixelOffsetMode.Half; gg.CompositingMode = CompositingMode.SourceCopy;
                gg.DrawImage(src, new Rectangle(0, 0, bmp.Width, bmp.Height), r, GraphicsUnit.Pixel);
            }
            Cache[(src, r, kx, ky)] = bmp; return bmp;
        }
    }
}
