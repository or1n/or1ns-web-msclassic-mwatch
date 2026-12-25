using System.Drawing;
using System.Globalization;
using MWatch.Services;
using Image = System.Drawing.Image;

namespace MWatch.Aura;

/// <summary>The active-buffs row of a vitals panel: game buff slots with the icon and the game's own countdown digits (data/game/countdown-digits.json: pixel masks on the 32 x 32 buff icon). Same maths as web overlay-buffs-row.mjs.</summary>
internal static class AuraBuffsRow
{
    /// <summary>A game picture from the hub, without waiting: null until it has arrived (the next frame has it).</summary>
    private static Image? Pic(string path) { var img = Icons.Cached(path, out var known); if (!known) Icons.Warm([path]); return img; }
    private static readonly (int X, int W)[] Large = [(0, 10), (11, 8), (20, 9), (30, 9), (40, 10), (51, 10), (62, 10), (73, 10), (84, 10), (95, 10)];
    private static readonly Dictionary<int, Bitmap> Painted = [];
    /// <summary>The seconds on an icon: the game's own cooldown digits where the game sets them on the 32 px icon (web drawSeconds).</summary>
    private static void Seconds(Graphics g, int value, RectangleF q)
    {
        if (!Painted.TryGetValue(value, out var bmp))
        {
            if (Pic("/data/sprites/hud/fonts/cooldown-large.png") is not { } atlas) return;
            var parts = value.ToString(CultureInfo.InvariantCulture).Select(ch => Large[ch - '0']).ToList();
            int at = (32 - (parts.Sum(p => p.W) - 2 * (parts.Count - 1))) / 2;
            bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var bg = Graphics.FromImage(bmp)) foreach (var (ax, w) in parts) { bg.DrawImage(atlas, new Rectangle(at, 10, w, 13), new Rectangle(ax, 0, w, 13), GraphicsUnit.Pixel); at += w - 2; }
            Painted[value] = bmp;
        }
        SharpScale.Draw(g, bmp, q);
    }

    /// <summary>The game draws a buff slot (with its picture and shade) slightly see-through; the numbers are solid (web SLOT_ALPHA).</summary>
    private const float SlotAlpha = 0.83f;
    /// <summary>An item at its own size, centred on whole game pixels; a skill icon fills the slot (web itemRect).</summary>
    private static void Picture(Graphics g, Image im, bool item, RectangleF q, float u)
    {
        if (item && im.Width <= 32 && im.Height <= 32) SharpScale.Draw(g, im, new RectangleF(q.X + (32 - im.Width) / 2 * u, q.Y + (32 - im.Height) / 2 * u, im.Width * u, im.Height * u));
        else SharpScale.Draw(g, im, q);
    }
    /// <summary>Slot, picture and shade as one 32 px picture at the slot's opacity.</summary>
    private static Bitmap SlotPicture(Image? im, bool item, int? shade)
    {
        var bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            var all = new Rectangle(0, 0, 32, 32);
            if (BuffSlot.Image is { } slot) g.DrawImage(slot, all);
            if (im is not null) g.DrawImage(im, item && im.Width <= 32 && im.Height <= 32 ? new Rectangle((32 - im.Width) / 2, (32 - im.Height) / 2, im.Width, im.Height) : all);
            if (shade is { } k && Pic($"/data/sprites/ui/SkillIcon/CoolTime/{k}.png") is { } grey) g.DrawImage(grey, all);
        }
        var faded = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (bmp) using (var fg = Graphics.FromImage(faded))
        {
            using var ia = new System.Drawing.Imaging.ImageAttributes(); ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = SlotAlpha });
            fg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor; fg.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            fg.DrawImage(bmp, new Rectangle(0, 0, 32, 32), 0, 0, 32, 32, GraphicsUnit.Pixel, ia);
        }
        return faded;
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
            var shade = PanelLayouts.ShadeIndex(buffs[i].Left, buffs[i].Duration);
            if (look.BuffStyle == "plate")
            {
                using var slotPicture = SlotPicture(buffs[i].Img, buffs[i].Item, shade); SharpScale.Draw(g, slotPicture, q);
            }
            else if (buffs[i].Img is { } im) Picture(g, im, buffs[i].Item, q, u);
            if (PanelLayouts.TimeShown(buffs[i].Left) is not { } t) continue;
            if (t.Seconds) Seconds(g, t.Value, q);
            else if (Pic($"/data/sprites/ui/Basic/ItemNo/{t.Value}.png") is { } no) SharpScale.Draw(g, no, new RectangleF(q.X + u, q.Y + s - (no.Height + 1) * u, no.Width * u, no.Height * u));
        }
    }
}
