using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using MWatch.Services;
using Image = System.Drawing.Image;

namespace MWatch.Aura;

/// <summary>The active-buffs row of a vitals panel: game buff slots with the icon and the game's own countdown digits (data/game/countdown-digits.json: pixel masks on the 32 x 32 buff icon). Same maths as web overlay-buffs-row.mjs.</summary>
internal static class AuraBuffsRow
{
    /// <summary>A game picture from the hub, without waiting: null until it has arrived (the next frame has it).</summary>
    private static Image? Pic(string path) { var img = Icons.Cached(path, out var known); if (!known) Icons.Warm([path]); return img; }
    /// <summary>The seconds: large, yellow, dark edged, with a warm glow, centred on the icon (web drawSeconds).</summary>
    private static void Seconds(Graphics g, int value, RectangleF q)
    {
        float s = q.Width; var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        using var family = GameFont.Family(); var style = family.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
        using var path = new GraphicsPath(); using var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        path.AddString(value.ToString(CultureInfo.InvariantCulture), family, (int)style, s * 0.6f, new PointF(q.X + s / 2, q.Y + s * 0.53f), format);
        // the glow: wider and fainter edges behind the dark one
        foreach (var (w, a) in new[] { (0.34f, 40), (0.26f, 70), (0.19f, 120) }) { using var glow = new Pen(Color.FromArgb(a, 255, 190, 0), s * w) { LineJoin = LineJoin.Round }; g.DrawPath(glow, path); }
        using (var edge = new Pen(Color.FromArgb(255, 20, 16, 10), s * 0.13f) { LineJoin = LineJoin.Round }) g.DrawPath(edge, path);
        var box = path.GetBounds();
        if (box.Height > 0) { using var fill = new LinearGradientBrush(new PointF(0, box.Top - 1), new PointF(0, box.Bottom + 1), Color.FromArgb(255, 247, 168), Color.FromArgb(242, 197, 24)); g.FillPath(fill, path); }
        g.SmoothingMode = sm;
    }

    /// <summary>The buffs row of a panel at (x, y): size, spacing and padding from <paramref name="r"/>, buff slot and background from the look.</summary>
    public static void Draw(Graphics g, float x, float y, IReadOnlyList<(Image? Img, double Left, bool Item, int Duration)> buffs, PanelRules.BuffSize r, VitalsLook look)
    {
        BuffSlot.Load(); var L = PanelLayouts.BuffsRow(buffs.Count, r.W, r.S, r.Gap, r.Pad, r.BoxX, r.BoxY); float s = (float)r.S, u = s / 32f;
        // the very same backdrop as the panel above it; None draws nothing
        if (look.BuffBack && look.Gradient != "off") PanelSkin.Backdrop(g, new RectangleF(x, y, (float)r.W, (float)L.H), look, (float)r.Unit);   // one game pixel as the panel draws it
        for (int i = 0; i < buffs.Count; i++)
        {
            var q = new RectangleF(x + (float)L.Slots[i].X, y + (float)L.Slots[i].Y, s, s);
            if (look.BoxBuffs) PanelSkin.Ops(g, VitalsSkins.Cornered(VitalsSkins.PlateFor(look.Gradient, q.X - r.BoxX, q.Y - r.BoxY, s + 2 * r.BoxX, s + 2 * r.BoxY, r.Unit), look.Corners));   // the background's section frame, one per buff
            if (look.BuffStyle == "plate" && BuffSlot.Image is { } slot) SharpScale.Draw(g, slot, q); if (buffs[i].Img is { } im) { float z = look.BuffStyle == "plate" && buffs[i].Item ? s * 0.7f : s; SharpScale.Draw(g, im, new RectangleF(q.X + (s - z) / 2, q.Y + (s - z) / 2, z, z)); }
            if (PanelLayouts.ShadeIndex(buffs[i].Left, buffs[i].Duration) is { } shade && Pic($"/data/sprites/ui/SkillIcon/CoolTime/{shade}.png") is { } grey) SharpScale.Draw(g, grey, q);
            if (PanelLayouts.TimeShown(buffs[i].Left) is not { } t) continue;
            if (t.Seconds) Seconds(g, t.Value, q);
            else if (Pic($"/data/sprites/ui/Basic/ItemNo/{t.Value}.png") is { } no) SharpScale.Draw(g, no, new RectangleF(q.X + u, q.Y + s - (no.Height + 1) * u, no.Width * u, no.Height * u));
        }
    }
}
