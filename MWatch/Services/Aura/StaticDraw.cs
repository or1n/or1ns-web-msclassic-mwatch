using System.Drawing;
using System.Drawing.Drawing2D;
using MWatch.Services;

namespace MWatch.Aura;

/// <summary>Draws the EXP cover (web/overlay-static.mjs): a ready-made gauge, a picture, or own words over the game's own empty bar.</summary>
internal static class StaticDraw
{
    // the panel behind EXP, one colour a bar row from row 38; flat under the gauge (web/overlay-static.mjs PANEL)
    private static readonly int[] Panel = [0x767a7e, 0x737679, 0x6c7174, 0x63686b, 0x585d63, 0x4e565a, 0x485056, 0x444c53, 0x424a50, 0x3f474c, 0x3c4549, 0x394247, 0x363f45, 0x343d42, 0x323b40, 0x31393e];
    private const int PanelRow = 38;
    private static readonly Color Trough = Color.FromArgb(204, 204, 204);
    private const string Frame = "/data/sprites/hud/gauge/frame-exp.png";

    public static void Cover(Graphics g, ElementDraw d)
    {
        var c = d.El.Cover!; var rects = CoverGeometry.Rects(c, d.AreaW, d.AreaH); if (rects.Count == 0) return;
        double u = c.At!.Unit * d.AreaH; var state = g.Save();
        g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.Half;
        var all = new List<Rectangle>();
        foreach (var r in rects)
        {
            var box = Snap(r.X, r.Y, r.W, r.H); all.Add(box);
            if (!r.Gauge)
            {
                int rows = Math.Max(1, (int)Math.Round(r.H / u));
                for (int i = 0; i < rows; i++)
                {
                    using var br = new SolidBrush(Color.FromArgb(unchecked((int)0xFF000000) | Panel[Math.Clamp(r.Row - PanelRow + i, 0, Panel.Length - 1)]));
                    var row = Snap(r.X, r.Y + i * r.H / rows, r.W, r.H / rows); g.FillRectangle(br, row.X, row.Y, row.Width, row.Height + 1);
                }
                continue;
            }
            using (var under = new SolidBrush(Color.FromArgb(unchecked((int)0xFF000000) | Panel[^1]))) g.FillRectangle(under, box);
            using (var t = new SolidBrush(Trough)) g.FillRectangle(t, Snap(r.X + u, r.Y + u, r.W - 2 * u, r.H - 2 * u));
            var f = Icons.Cached(Frame, out var known); if (!known) Icons.Warm([Frame]);
            if (f is null) continue;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(f, box, 0, 0, f.Width, f.Height, GraphicsUnit.Pixel);
        }
        // a ready-made cover is only the gauge; the number and percentage keep the game's own empty panel
        if (c.Fill == "template") Template(g, c.Template, rects, u);
        else
        {
            using var clip = new Region(Rectangle.Empty); foreach (var r in all) clip.Union(r); g.SetClip(clip, CombineMode.Intersect);
            var u0 = all.Aggregate(Rectangle.Union);
            if (c.Fill == "image" && c.Image.Length > 0 && Icons.Get(c.Image) is { } img)
            {
                double s = Math.Max((double)u0.Width / img.Width, (double)u0.Height / img.Height); int dw = (int)Math.Ceiling(img.Width * s), dh = (int)Math.Ceiling(img.Height * s);
                SharpScale.Draw(g, img, new RectangleF(u0.X + (u0.Width - dw) / 2f, u0.Y + (u0.Height - dh) / 2f, dw, dh));
            }
            else if (c.Fill == "text" && d.El.Parts.Text is { Str.Length: > 0 } tx)
            {
                float px = (float)Math.Max(8, Math.Min(u0.Height, 11 * u));
                using var font = new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel); using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                var at = new RectangleF(u0.X + (float)u, u0.Y + (float)u, u0.Width, u0.Height); g.DrawString(tx.Str, font, Brushes.Black, at, fmt);
                using var ink = new SolidBrush(AlertRender.Parse(tx.Color, Color.White)); g.DrawString(tx.Str, font, ink, (RectangleF)u0, fmt);
            }
        }
        g.Restore(state);
    }

    /// <summary>A ready-made cover: the steps of CoverTemplates, each clipped to its rect.</summary>
    private static bool Template(Graphics g, string id, List<CoverRect> rects, double u)
    {
        var pics = new Dictionary<string, System.Drawing.Image>();
        foreach (var (key, path) in CoverTemplates.Assets) { var img = Icons.Cached(path, out var known); if (!known) Icons.Warm([path]); if (img is not null) pics[key] = img; }
        if (CoverTemplates.Build(id, rects, u, pics.ToDictionary(p => p.Key, p => (p.Value.Width, p.Value.Height))) is not { } ops) return false;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        var brushes = new Dictionary<string, SolidBrush>(); var clip = g.Save(); int at = -1;
        foreach (var (n, op) in ops)
        {
            if (n != at) { g.Restore(clip); clip = g.Save(); at = n; var r = rects[n]; g.SetClip(Snap(r.X, r.Y, r.W, r.H), CombineMode.Intersect); }
            var to = new Rectangle(op.X, op.Y, op.W, op.H);
            if (op.Picture) g.DrawImage(pics[op.Key], to, op.Sx, op.Sy, op.Sw, op.Sh, GraphicsUnit.Pixel);
            else
            {
                if (!brushes.TryGetValue(op.Key, out var br)) brushes[op.Key] = br = new SolidBrush(ColorTranslator.FromHtml(op.Key));
                g.FillRectangle(br, to);
            }
        }
        g.Restore(clip); foreach (var br in brushes.Values) br.Dispose();
        return true;
    }

    /// <summary>How many of the ready-made covers' pictures are loaded: a change means the cover has to be drawn again.</summary>
    public static int Loaded() => CoverTemplates.Assets.Values.Count(p => Icons.Cached(p, out _) is not null);

    private static Rectangle Snap(double x, double y, double w, double h)
    {
        int x0 = (int)Math.Round(x), y0 = (int)Math.Round(y);
        return new Rectangle(x0, y0, Math.Max(1, (int)Math.Round(x + w) - x0), Math.Max(1, (int)Math.Round(y + h) - y0));
    }
}
