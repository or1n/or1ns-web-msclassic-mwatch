using System.Drawing;
using System.Drawing.Text;
using MWatch.Services;

namespace MWatch.Aura;

/// <summary>The vitals info panel: rows of label (left) and value (right) on the game's dark panel in the game's UI font. Same maths as web overlay-info.mjs.</summary>
internal static class AuraInfo
{
    public static PanelLayouts.InfoLayout Draw(Graphics g, int x, int y, int w, IReadOnlyList<(string Label, string Value)> rows, int k, bool labels = true)
    {
        var L = PanelLayouts.Info(rows.Count, w, k); GaugeSprites.DrawPanelOutlined(g, new Rectangle(x, y, w, L.H), k);
        using var fam = GameFont.Family(); using var font = new Font(fam, L.FontPx, FontStyle.Regular, GraphicsUnit.Pixel);
        var st = g.TextRenderingHint; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var left = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center }; using var right = new StringFormat(left) { Alignment = StringAlignment.Far };
        using var shadow = new SolidBrush(Color.FromArgb(176, 0, 0, 0)); using var lab = new SolidBrush(Color.FromArgb(230, 230, 230)); using var val = new SolidBrush(Color.FromArgb(255, 210, 60));
        for (int i = 0; i < rows.Count; i++)
        {
            float my = y + L.RowY[i], h = L.RowH;
            if (labels) { g.DrawString(rows[i].Label, font, shadow, new RectangleF(x + L.LabelX + k, my + k, w, h), left); g.DrawString(rows[i].Label, font, lab, new RectangleF(x + L.LabelX, my, w, h), left); }
            var rr = new RectangleF(x, my, L.ValueRight, h); g.DrawString(rows[i].Value, font, shadow, new RectangleF(rr.X + k, rr.Y + k, rr.Width, rr.Height), right); g.DrawString(rows[i].Value, font, val, rr, right);
        }
        g.TextRenderingHint = st; return L;
    }
}
