namespace MWatch.Aura;

/// <summary>Pure maths of the element effects: the glow's blur size and a Gaussian blur of an alpha mask.</summary>
public static class GlowMaths
{
    public static double Blur(double strength, double areaH, double iconH) => strength / 100 * Math.Max(Math.Max(0.03 * areaH, 0.5 * iconH), 30);

    /// <summary>A Gaussian blur as three box blurs (the usual approximation); pixels outside the mask are empty.</summary>
    public static void Gaussian(byte[] a, int w, int h, double sigma)
    {
        int size = (int)Math.Floor(Math.Sqrt(4 * sigma * sigma + 1)); if (size % 2 == 0) size++;
        int r = size / 2; if (r < 1) return;
        var tmp = new byte[a.Length];
        for (int pass = 0; pass < 3; pass++) { Box(a, tmp, h, w, w, 1, r); Box(tmp, a, w, h, 1, w, r); }
    }

    /// <summary>One box blur along lines: lines x length samples, lineStep between lines, step between samples.</summary>
    private static void Box(byte[] src, byte[] dst, int lines, int length, int lineStep, int step, int r)
    {
        int size = 2 * r + 1;
        for (int l = 0; l < lines; l++)
        {
            int at = l * lineStep, sum = 0;
            for (int i = 0; i < Math.Min(r, length); i++) sum += src[at + i * step];
            for (int i = 0; i < length; i++)
            {
                if (i + r < length) sum += src[at + (i + r) * step];
                if (i - r - 1 >= 0) sum -= src[at + (i - r - 1) * step];
                dst[at + i * step] = (byte)((sum + size / 2) / size);
            }
        }
    }
}
