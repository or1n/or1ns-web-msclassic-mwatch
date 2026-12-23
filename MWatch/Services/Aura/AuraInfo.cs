using System.Drawing;
using System.Drawing.Text;

namespace MWatch.Aura;

/// <summary>The details grid of the vitals panel: label left, value right, the map full width, in the game's UI font on the panel's own backdrop. Same as web overlay-info.mjs drawGrid.</summary>
internal static class AuraInfo
{
    public static void DrawGrid(Graphics g, float x, float y, PanelRules.Grid grid, IReadOnlyList<(string Label, string Value)> rows, bool labels = true, bool solid = true, bool light = false, uint labelBox = 0, bool framed = false, double padX = 0, double track = 0)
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
            using var one = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormat.GenericTypographic.FormatFlags | StringFormatFlags.MeasureTrailingSpaces };
            float Width(string t) => track == 0 ? g.MeasureString(t, font, int.MaxValue, StringFormat.GenericTypographic).Width : t.Sum(ch => g.MeasureString(ch.ToString(), font, int.MaxValue, one).Width) + (float)(track * Math.Max(0, t.Length - 1));
            void Text(string t, RectangleF r, Brush b, StringFormat f)
            {
                if (track == 0) { g.DrawString(t, font, b, r, f); return; }
                float x = f.Alignment == StringAlignment.Far ? r.Right - Width(t) : r.X;
                foreach (var ch in t) { float cw = g.MeasureString(ch.ToString(), font, int.MaxValue, one).Width; g.DrawString(ch.ToString(), font, b, new RectangleF(x, r.Y, cw + 4, r.Height), left); x += cw + (float)track; }
            }
            float vw = Math.Min(w, Width(value));
            void Put(string t, RectangleF r, Brush b, StringFormat f) { Text(t, new RectangleF(r.X + 1, r.Y + 1, r.Width, r.Height), shadow, f); Text(t, r, b, f); }
            float px = (float)padX, max = Math.Max(1, w - vw - 8 - 2 * px), lx = x0 + 2 + px;
            if (labels && labelBox != 0)
            {
                using var box = new SolidBrush(PanelSkin.C(labelBox)); g.FillRectangle(box, lx - 2, y0 + h / 2 - 6, Math.Min(max, Width(label)) + 4, 12);
                Text(label, new RectangleF(lx, y0, max, h), Brushes.White, left);
            }
            else if (labels) Put(label, new RectangleF(lx, y0, max, h), lab, left);
            Put(value, new RectangleF(x0, y0, w - 2 - px, h), val, right);
        }
        g.TextRenderingHint = st;
    }
}
