using System.Drawing;
using System.Drawing.Drawing2D;

namespace MWatch.Aura;

/// <summary>Where the vitals panel and its buffs row go on the screen for one frame (web overlay-panel.mjs drawVitalsPanel).</summary>
internal sealed record PanelPlan(PanelRules.Panel? Panel, double Left, double Top, double U, VitalsLook Look, string[] Stats, (string Label, string Value)[] Rows, double BuffX, double BuffY, PanelRules.BuffSize? Buffs)
{
    public RectangleF Bounds
    {
        get
        {
            var r = Panel is null ? RectangleF.Empty : new RectangleF((float)Left, (float)Top, (float)(Panel.W * U), (float)(Panel.H * U));
            if (Buffs is not { } q) return r;
            var b = new RectangleF((float)BuffX, (float)BuffY, (float)q.W, (float)q.H);
            return r.IsEmpty ? b : RectangleF.Union(r, b);
        }
    }

    public static PanelPlan Make(ElementDraw d)
    {
        var el = d.El; var sh = el.Show!; var P = d.Placed.Parts; var look = el.Look ?? VitalsLook.Game; double H = d.AreaH, W = d.AreaW, u = PanelRules.Scale(H, el.Scale);
        var stats = new List<string>(); if (sh.Hp) stats.Add("hp"); if (sh.Mp) stats.Add("mp"); if (sh.Exp) stats.Add("exp");
        int map = d.Rows.Count(r => r.Label == "Map"), n = d.Rows.Length - map;
        PanelRules.Panel? panel = null; double left = 0, top = 0, bx = 0, by = 0;
        var buffs = sh.Buffs && d.Buffs.Count > 0 ? PanelRules.Buffs(look, u, d.Buffs.Count) : null; bool above = el.BuffsAttach != "below", alone = el.BuffsAttach == "alone", drawn = false;
        var boxes = new List<double[]>(); if (P.TryGetValue("bar", out var bb)) boxes.Add(bb); if (P.TryGetValue("text", out var tb)) boxes.Add(tb);
        if (boxes.Count > 0 && (stats.Count > 0 || d.Rows.Length > 0))
        {
            double x0 = boxes.Min(b => b[0]), y0 = boxes.Min(b => b[1]); double[] u0 = [x0, y0, boxes.Max(b => b[0] + b[2]) - x0, boxes.Max(b => b[1] + b[3]) - y0];
            double w = Math.Max(u0[2] / u, d.Rows.Length > 0 ? PanelRules.MinW : 0);
            panel = PanelRules.Layout(w, u0[3] / u, look, stats.Count, n, map > 0, el.Order);
            // the glued buffs row stays on the screen too: the panel makes room for it
            (left, top) = PanelRules.Place(u0, w * u, panel.H * u, W, H, buffs is not null && !alone ? buffs.H + look.BuffDistance * u : 0, above); drawn = true;
            if (buffs is not null && !alone) (bx, by) = PanelRules.GluedBuffs(buffs, left, top, w * u, panel.H * u, above, W, H, look.BuffAlign, look.BuffDistance * u);
        }
        if (buffs is not null && (!drawn || alone))
        {
            if (P.TryGetValue("buffs", out var pb)) (bx, by) = (Math.Round(pb[0] + (pb[2] - buffs.W) / 2), Math.Round(pb[1]));
            else if (alone) (bx, by) = (Math.Round((W - buffs.W) / 2), Math.Round(H * 0.01));
            else buffs = null;
        }
        return new PanelPlan(panel, Math.Round(left), Math.Round(top), u, look, [.. stats], d.Rows, bx, by, buffs);
    }

    /// <summary>One backdrop for the whole panel, then the blocks, the grid and the buffs row.</summary>
    public void Draw(Graphics g, ElementDraw d, Action<Graphics, RectangleF, string> block)
    {
        if (Panel is { } p)
        {
            var saved = g.Save();
            g.TranslateTransform((float)Left, (float)Top); g.ScaleTransform((float)U, (float)U); g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
            PanelSkin.Backdrop(g, new RectangleF(0, 0, (float)p.W, (float)p.H), Look, 1);
            foreach (var b in p.Blocks) block(g, new RectangleF((float)b.X, (float)b.Y, (float)b.W, (float)b.H), Stats[b.Stat]);
            if (p.Grid is { } gr)
            {
                var rows = Rows.OrderBy(r => r.Label == "Map" ? 1 : 0).ToArray();
                double gx = PanelRules.Pad, gy = p.GridY; var skin = VitalsSkins.Of(Look.Gradient);
                if (Look.BoxDetails) foreach (var c in gr.Cells) PanelSkin.Ops(g, VitalsSkins.Cornered(VitalsSkins.PlateFor(Look.Gradient, gx + c.X - 1, gy + c.Y + 0.5, c.W + 2, c.H - 1, 1), Look.Corners));
                if (Look.BoxDetails) PanelSkin.Ops(g, VitalsSkins.SpineFor(Look.Gradient, [.. gr.Cells.Where(c => c.W < gr.W).Select(c => (gx + c.X, gy + c.Y, c.W, c.H))], 1));
                AuraInfo.DrawGrid(g, (float)PanelRules.Pad, (float)p.GridY, gr, rows, d.El.InfoLabels, Look.Gradient != "off", skin.Light, Look.Gradient == "off" || !Look.BoxDetails ? 0 : skin.LabelBox, Look.BoxDetails && Look.Gradient != "off" && skin.Plate is not null, Look.CellPadX, Look.DetailTrack);
            }
            g.Restore(saved);
        }
        if (Buffs is { } q) AuraBuffsRow.Draw(g, (float)BuffX, (float)BuffY, d.Buffs, q, Look);
    }
}
