using Image = System.Drawing.Image;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MWatch.Services;

/// <summary>
/// One way every overlay draws game pictures (icons, key caps, gauge parts, number glyphs) at ANY scale, sharp.
/// A whole-number factor is drawn with nearest-neighbour: hard pixels, like the game. Any other factor (133 %, 351 %) is drawn "sharp-bilinear":
/// the picture is first enlarged to the next whole number with nearest-neighbour, then brought down to the exact size with a smooth filter,
/// so every source pixel stays a clean block and only the block edges are blended. The same rule is used by the web overlay (image-rendering: pixelated).
/// </summary>
internal static class SharpScale
{
    private static readonly Dictionary<(Image, Rectangle, int), Bitmap> Cache = new();

    /// <summary>The whole-number factor to enlarge by first (1 when the factor is already whole or below one).</summary>
    public static int Step(double factor) => factor <= 1.0005 || Math.Abs(factor - Math.Round(factor)) < 0.002 ? 1 : (int)Math.Ceiling(factor);

    public static void Draw(Graphics g, Image src, RectangleF dest, Rectangle srcRect)
    {
        if (srcRect.Width <= 0 || srcRect.Height <= 0 || dest.Width <= 0 || dest.Height <= 0) return;
        double factor = dest.Width / srcRect.Width;
        var oi = g.InterpolationMode; var po = g.PixelOffsetMode;
        try
        {
            int k = Step(factor);
            if (k == 1 && factor > 1.0005)
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(src, dest, srcRect, GraphicsUnit.Pixel);
            }
            else if (k == 1)
            {
                g.InterpolationMode = factor < 0.9995 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(src, dest, srcRect, GraphicsUnit.Pixel);
            }
            else
            {
                var big = Enlarged(src, srcRect, k);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(big, dest, new Rectangle(0, 0, big.Width, big.Height), GraphicsUnit.Pixel);
            }
        }
        finally { g.InterpolationMode = oi; g.PixelOffsetMode = po; }
    }

    public static void Draw(Graphics g, Image src, RectangleF dest) => Draw(g, src, dest, new Rectangle(0, 0, src.Width, src.Height));

    private static Bitmap Enlarged(Image src, Rectangle r, int k)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue((src, r, k), out var hit)) return hit;
            if (Cache.Count > 96) { foreach (var b in Cache.Values) b.Dispose(); Cache.Clear(); }
            var bmp = new Bitmap(r.Width * k, r.Height * k, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var gg = Graphics.FromImage(bmp))
            {
                gg.InterpolationMode = InterpolationMode.NearestNeighbor; gg.PixelOffsetMode = PixelOffsetMode.Half; gg.CompositingMode = CompositingMode.SourceCopy;
                gg.DrawImage(src, new Rectangle(0, 0, bmp.Width, bmp.Height), r, GraphicsUnit.Pixel);
            }
            Cache[(src, r, k)] = bmp; return bmp;
        }
    }
}
