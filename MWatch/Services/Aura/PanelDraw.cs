using System.Drawing;
using System.Drawing.Drawing2D;

namespace MWatch.Aura;

/// <summary>Where the vitals panel and its buffs row go on the screen for one frame (web overlay-panel.mjs drawVitalsPanel).</summary>
internal sealed record PanelPlan(PanelRules.Panel? Panel, double Left, double Top, double U, VitalsLook Look, string[] Stats, (string Label, string Value)[] Rows, double BuffX, double BuffY, double BuffW, int BuffS)
{
    public RectangleF Bounds
    {
        get
        {
            var r = Panel is null ? RectangleF.Empty : new RectangleF((float)Left, (float)Top, (float)(Panel.W * U), (float)(Panel.H * U));
            if (BuffS <= 0) return r;
            var b = new RectangleF((float)BuffX, (float)BuffY, (float)BuffW, BuffS * 1.5f);
            return r.IsEmpty ? b : RectangleF.Union(r, b);
        }
    }

    public static PanelPlan Make(ElementDraw d)
    {
        var el = d.El; var sh = el.Show!; var P = d.Placed.Parts; var look = el.Look ?? VitalsLook.Game; double H = d.AreaH, W = d.AreaW, u = PanelRules.Scale(H, el.Scale);
        var stats = new List<string>(); if (sh.Hp) stats.Add("hp"); if (sh.Mp) stats.Add("mp"); if (sh.Exp) stats.Add("exp");
        int map = d.Rows.Count(r => r.Label == "Map"), n = d.Rows.Length - map;
        PanelRules.Panel? panel = null; double left = 0, top = 0, height = 0; double? drawnTop = null;
        var boxes = new List<double[]>(); if (P.TryGetValue("bar", out var bb)) boxes.Add(bb); if (P.TryGetValue("text", out var tb)) boxes.Add(tb);
        if (boxes.Count > 0 && (stats.Count > 0 || d.Rows.Length > 0))
        {
            double x0 = boxes.Min(b => b[0]), y0 = boxes.Min(b => b[1]); double[] u0 = [x0, y0, boxes.Max(b => b[0] + b[2]) - x0, boxes.Max(b => b[1] + b[3]) - y0];
            double w = Math.Max(u0[2] / u, d.Rows.Length > 0 ? PanelRules.MinW : 0);
            panel = PanelRules.Layout(w, u0[3] / u, look, stats.Count, n, map > 0, el.Order);
            height = panel.H * u; (left, top) = PanelRules.Place(u0, w * u, height, W, H); drawnTop = top;
        }
        double bx = 0, by = 0, bw = 0; int s = 0; P.TryGetValue("buffs", out var pb);
        if (sh.Buffs && d.Buffs.Count > 0 && (pb is not null || el.BuffsAttach == "alone"))
        {
            s = Math.Max(8, (int)Math.Round((el.Parts.Icon?.Size ?? 4) / 100 * H * el.Scale));
            (bx, by, bw) = PanelRules.Buffs(pb, el.BuffsAttach == "alone", el.BuffsAttach == "below", drawnTop, height, d.Buffs.Count, s, W, H);
        }
        return new PanelPlan(panel, Math.Round(left), Math.Round(top), u, look, [.. stats], d.Rows, bx, by, bw, s);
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
                AuraInfo.DrawGrid(g, (float)PanelRules.Pad, (float)p.GridY, gr, rows, d.El.InfoLabels, Look.Gradient != "off", Look.Gradient == "white");
            }
            g.Restore(saved);
        }
        if (BuffS > 0) AuraBuffsRow.Draw(g, (int)Math.Round(BuffX), (int)Math.Round(BuffY), (int)Math.Round(BuffW), d.Buffs, BuffS, look: Look);
    }
}
