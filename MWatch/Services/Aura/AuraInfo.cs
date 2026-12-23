using System.Drawing;
using System.Drawing.Text;

namespace MWatch.Aura;

/// <summary>The details grid of the vitals panel: label left, value right, the map full width, in the game's UI font on the panel's own backdrop. Same as web overlay-info.mjs drawGrid.</summary>
internal static class AuraInfo
{
    public static void DrawGrid(Graphics g, float x, float y, PanelRules.Grid grid, IReadOnlyList<(string Label, string Value)> rows, bool labels = true, bool solid = true, bool light = false, uint labelBox = 0, bool framed = false)
    {
        using var fam = GameFont.Family(); using var font = new Font(fam, (float)PanelRules.FontPx, FontStyle.Regular, GraphicsUnit.Pixel);
        var st = g.TextRenderingHint; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var left = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using var right = new StringFormat(left) { Alignment = StringAlignment.Far };
        using var shadow = new SolidBrush(PanelSkin.C(light ? PanelRules.WhiteShadow : PanelRules.Shadow)); using var lab = new SolidBrush(PanelSkin.C(light ? PanelRules.Ink : PanelRules.Label)); using var val = new SolidBrush(PanelSkin.C(light ? PanelRules.InkValue : PanelRules.Value)); using var line = new SolidBrush(PanelSkin.C(light ? PanelRules.WhiteRowLine : PanelRules.RowLine));
        foreach (var c in grid.Cells)
        {
            if (c.Row >= rows.Count) continue;
            float x0 = x + (float)c.X, y0 = y + (float)c.Y, w = (float)c.W, h = (float)c.H; var (label, value) = rows[c.Row];
            if (solid && !framed) g.FillRectangle(line, x0, y0 + h - 1, w, 1);
            float vw = Math.Min(w, g.MeasureString(value, font, int.MaxValue, StringFormat.GenericTypographic).Width);
            void Put(string t, RectangleF r, Brush b, StringFormat f) { g.DrawString(t, font, shadow, new RectangleF(r.X + 1, r.Y + 1, r.Width, r.Height), f); g.DrawString(t, font, b, r, f); }
            float max = Math.Max(1, w - vw - 8);
            if (labels && labelBox != 0)
            {
                using var box = new SolidBrush(PanelSkin.C(labelBox)); g.FillRectangle(box, x0, y0 + 2, Math.Min(max, g.MeasureString(label, font, int.MaxValue, StringFormat.GenericTypographic).Width) + 4, h - 4);
                g.DrawString(label, font, Brushes.White, new RectangleF(x0 + 2, y0, max, h), left);
            }
            else if (labels) Put(label, new RectangleF(x0 + 2, y0, max, h), lab, left);
            Put(value, new RectangleF(x0, y0, w - 2, h), val, right);
        }
        g.TextRenderingHint = st;
    }
}
