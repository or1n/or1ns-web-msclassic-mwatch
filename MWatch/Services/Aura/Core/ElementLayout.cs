namespace MWatch.Aura;

/// <summary>Boxes [x, y, w, h] of one element's parts, relative to the element's own top-left (hug), and the element's size.</summary>
public sealed record ElementBoxes(double W, double H, IReadOnlyDictionary<string, double[]> Parts);
/// <summary>An element placed on the screen: its box and its part boxes in absolute px.</summary>
public sealed record PlacedElement(double[] Box, IReadOnlyDictionary<string, double[]> Parts);

/// <summary>
/// v4 element layout (port of formulas/overlay-layout.mjs; the vectors are overlay-v4-layout-vectors.json). Icon = size % of H, square. Key = square,
/// side = icon * size / 100 (auto or match: the text line height). Text px = size % of H, line 1.2 em, width estimated at 0.55 em a character. Bar = w % of W, h % of H.
/// Part place: <c>at</c> is one of 9 points on the icon; icon and key sit INSIDE, text and bar OUTSIDE (own opposite edge touches the point); then ox/oy in % of the icon.
/// </summary>
public static class ElementLayout
{
    private static readonly double[] Col = [0, 0.5, 1];
    private const double EmW = 0.55, Line = 1.2, RowChars = 14, IconDefault = 4, BarW = 20, BarH = 2;
    public static double R2(double n) => Math.Floor(n * 100 + 0.5) / 100;

    private static double[] Attach(int at, double ox, double oy, double[] icon, double w, double h, bool inside)
    {
        int c = at % 3, r = at / 3; double px = icon[0] + Col[c] * icon[2], py = icon[1] + Col[r] * icon[3];
        double fx = inside ? Col[c] : 1 - Col[c], fy = inside ? Col[r] : 1 - Col[r];
        return [px - fx * w + ox / 100 * icon[2], py - fy * h + oy / 100 * icon[3], w, h];
    }

    private static double[] Union(IEnumerable<double[]> boxes)
    {
        var b = boxes.ToArray(); if (b.Length == 0) return [0, 0, 0, 0];
        double x0 = b.Min(q => q[0]), y0 = b.Min(q => q[1]), x1 = b.Max(q => q[0] + q[2]), y1 = b.Max(q => q[1] + q[3]);
        return [x0, y0, x1 - x0, y1 - y0];
    }

    /// <param name="buffCount">active buffs for a buffs row (default 3, as the vectors)</param>
    public static ElementBoxes Layout(Element el, double W, double H, int buffCount = 3)
    {
        var p = el.Parts; double k = el.Scale;
        double icon = (p.Icon?.Size ?? IconDefault) / 100 * H * k, tpx = (p.Text?.Size ?? 4) / 100 * H * k;
        double key = p.Key is null ? 0 : p.Key.Match || double.IsNaN(p.Key.Size) ? tpx * Line : icon * p.Key.Size / 100;
        double barW = (p.Bar is null || double.IsNaN(p.Bar.W) ? BarW : p.Bar.W) / 100 * W * k, barH = (p.Bar is null || double.IsNaN(p.Bar.H) ? BarH : p.Bar.H) / 100 * H * k;
        var parts = new Dictionary<string, double[]>();
        if (el.IsPanel)
        {
            // ONE panel: bars (hp, mp, exp), then the details / map lines (order), the buffs row glued above or below; "alone" is its own box (LayoutDocument)
            var sh = el.Show!; int nb = sh.BarCount; int lines = (sh.Details ? el.Details!.Length : 0) + (sh.Map ? 1 : 0); var blocks = new List<(string K, double[] B)>();
            double[]? bars = nb > 0 ? [0, 0, barW, nb * barH + (nb - 1) * barH * 0.25] : null, text = lines > 0 || (sh.Details && nb == 0) ? [0, 0, RowChars * EmW * tpx, Math.Max(1, lines) * Line * tpx] : null;
            foreach (var (kk, bx) in el.Order == "details-first" ? new[] { ("text", text), ("bar", bars) } : new[] { ("bar", bars), ("text", text) }) if (bx is not null) blocks.Add((kk, bx));
            double y = 0; foreach (var (kk, bx) in blocks) { parts[kk] = [0, y, bx[2], bx[3]]; y += bx[3] + barH * 0.25; }
            double g = icon * 0.1, bw = buffCount * icon + (buffCount - 1) * g;
            if (sh.Buffs && blocks.Count == 0) parts["buffs"] = [0, 0, bw, icon];
            else if (sh.Buffs && el.BuffsAttach != "alone")
            {
                double top = blocks.Min(q => parts[q.K][1]), end = parts.Values.Max(q => q[1] + q[3]), gap = 0.01 * H;
                parts["buffs"] = [0, el.BuffsAttach == "above" ? top - gap - icon : end + gap, bw, icon];
            }
        }
        else
        {
            double[] ib = [0, 0, icon, icon]; parts["icon"] = ib;
            if (p.Key is { On: true } ky) parts["key"] = Attach(ky.At, ky.Ox, ky.Oy, ib, key, key, true);
            if (p.Text is { On: true } tx) parts["text"] = Attach(tx.At, tx.Ox, tx.Oy, ib, tx.Str.Length * EmW * tpx, Line * tpx, false);
            if (p.Bar is { On: true }) parts["bar"] = Attach(0, 0, 0, ib, barW, barH, false);
            if (p.Icon is { On: false }) parts.Remove("icon");
        }
        var b = Union(parts.Values); var outp = new Dictionary<string, double[]>();
        foreach (var (name, v) in parts) outp[name] = [R2(v[0] - b[0]), R2(v[1] - b[1]), R2(v[2]), R2(v[3])];
        return new ElementBoxes(R2(b[2]), R2(b[3]), outp);
    }

    /// <summary>Top-left of a hug box bw x bh whose anchor point sits at the screen's anchor point plus the offset.</summary>
    public static (double X, double Y) PlaceBox(double bw, double bh, Place place, double W, double H)
    {
        int c = place.Anchor % 3, r = place.Anchor / 3;
        return (R2(Col[c] * W + place.Dx / 100 * W - Col[c] * bw), R2(Col[r] * H + place.Dy / 100 * H - Col[r] * bh));
    }

    /// <summary>The panel's own buffs row when buffsAttach is "alone": top-centre, 1 % down, key id-buffs.</summary>
    private static void Alone(Element e, double W, double H, int buffCount, Dictionary<string, PlacedElement> outp)
    {
        if (!e.IsPanel || e.Show is not { Buffs: true, AnyBesidesBuffs: true } || e.BuffsAttach != "alone") return;
        double icon = (e.Parts.Icon?.Size ?? IconDefault) / 100 * H * e.Scale, w = buffCount * icon + (buffCount - 1) * icon * 0.1; var (x, y) = PlaceBox(w, icon, new Place(1, 0, 1), W, H);
        double[] bx = [x, y, R2(w), R2(icon)]; outp[e.Id + "-buffs"] = new PlacedElement(bx, new Dictionary<string, double[]> { ["buffs"] = bx });
    }

    private static PlacedElement Put(ElementBoxes l, double x, double y)
    {
        var parts = l.Parts.ToDictionary(kv => kv.Key, kv => new[] { R2(x + kv.Value[0]), R2(y + kv.Value[1]), kv.Value[2], kv.Value[3] });
        return new PlacedElement([R2(x), R2(y), l.W, l.H], parts);
    }

    /// <summary>Every element that is on, in absolute px: individual groups use each element's place, a merged group is one block placed once.</summary>
    public static Dictionary<string, PlacedElement> LayoutDocument(ElementDoc doc, double W, double H, int buffCount = 3)
    {
        var outp = new Dictionary<string, PlacedElement>();
        var lay = doc.Elements.Where(e => e.On).Select(e => (e, l: Layout(e, W, H, buffCount))).ToList();
        var done = new HashSet<string>();
        foreach (var (e, l) in lay)
        {
            var g = doc.GroupOf(e);
            if (g is null || !g.Merged) { var (x, y) = PlaceBox(l.W, l.H, e.Place, W, H); outp[e.Id] = Put(l, x, y); Alone(e, W, H, buffCount, outp); continue; }
            if (!done.Add(g.Id)) continue;
            var mem = lay.Where(m => m.e.Group == g.Id).ToList(); double gap = g.Gap / 100 * H; int n = mem.Count;
            int perCol = Math.Clamp(g.Rows, 1, Math.Max(1, n));   // a grid fills column by column, at most Rows high
            int rowsN = g.Flow == "grid" ? perCol : g.Flow == "column" ? n : 1, cols = g.Flow == "grid" ? (int)Math.Ceiling(n / (double)perCol) : g.Flow == "column" ? 1 : n;
            var cw = new double[cols]; var rh = new double[rowsN]; var pos = new (int C, int R)[n];
            for (int i = 0; i < n; i++)
            {
                int c = g.Flow == "grid" ? i / perCol : g.Flow == "column" ? 0 : i, r = g.Flow == "grid" ? i % perCol : g.Flow == "column" ? i : 0;
                cw[c] = Math.Max(cw[c], mem[i].l.W); rh[r] = Math.Max(rh[r], mem[i].l.H); pos[i] = (c, r);
            }
            double Off(double[] a, int i) { double s = 0; for (int q = 0; q < i; q++) s += a[q] + gap; return s; }
            double gw = cw.Sum() + gap * (cols - 1), gh = rh.Sum() + gap * (rowsN - 1); var (gx, gy) = PlaceBox(gw, gh, g.Place, W, H);
            for (int i = 0; i < n; i++) { outp[mem[i].e.Id] = Put(mem[i].l, gx + Off(cw, pos[i].C), gy + Off(rh, pos[i].R)); Alone(mem[i].e, W, H, buffCount, outp); }
        }
        return outp;
    }
}
