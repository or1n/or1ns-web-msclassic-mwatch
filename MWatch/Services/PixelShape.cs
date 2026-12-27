namespace MWatch.Services;

/// <summary>Cuts a key picture down to its own shape (shared/js/pixel-shape.mjs): plate colours reached from the edge go, a 1 px outline follows the rest.</summary>
public static class PixelShape
{
    /// <summary>bgra: 4 bytes a pixel, blue first. plates: 0xRRGGBB. Returns a new array, or the input when too little would be left.</summary>
    public static byte[] Shape(byte[] bgra, int w, int h, int[] plates, int tolerance = 24, int outline = 0x262A34, double minKeep = 0.3)
    {
        var gone = new bool[w * h]; var stack = new Stack<int>();
        bool Plate(int i) => bgra[i * 4 + 3] < 8 || plates.Any(c => Math.Abs(bgra[i * 4 + 2] - (c >> 16 & 255)) + Math.Abs(bgra[i * 4 + 1] - (c >> 8 & 255)) + Math.Abs(bgra[i * 4] - (c & 255)) <= tolerance);
        void Seed(int x, int y) { if (x < 0 || y < 0 || x >= w || y >= h) return; int i = y * w + x; if (!gone[i] && Plate(i)) { gone[i] = true; stack.Push(i); } }
        for (int x = 0; x < w; x++) { Seed(x, 0); Seed(x, h - 1); }
        for (int y = 0; y < h; y++) { Seed(0, y); Seed(w - 1, y); }
        while (stack.Count > 0) { int i = stack.Pop(), x = i % w, y = i / w; Seed(x - 1, y); Seed(x + 1, y); Seed(x, y - 1); Seed(x, y + 1); }
        if (gone.Count(g => !g) < w * h * minKeep) return bgra;
        var o = (byte[])bgra.Clone();
        bool Body(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && !gone[y * w + x];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x; if (!gone[i]) continue;
            bool edge = false; for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if ((dx != 0 || dy != 0) && Body(x + dx, y + dy)) edge = true;
            if (edge) { o[i * 4] = (byte)outline; o[i * 4 + 1] = (byte)(outline >> 8); o[i * 4 + 2] = (byte)(outline >> 16); o[i * 4 + 3] = 255; }
            else { o[i * 4] = o[i * 4 + 1] = o[i * 4 + 2] = o[i * 4 + 3] = 0; }
        }
        return o;
    }
}
