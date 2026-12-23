using System.Drawing;
using System.Drawing.Drawing2D;
using MWatch.Services;

namespace MWatch.Aura;

/// <summary>
/// Sharp lettering with its own effects (shared canvas-text.mjs and web overlay-bar-text.mjs): the game's UI font drawn as shapes at the final size,
/// with a dark outline, a drop shadow and a glow that can each be turned on. y is the top of the digits and size is their height.
/// </summary>
internal static class GaugeText
{
    private const float Cap = 0.73f;   // height of a digit in ems
    public const string Dark = "#14161a";
    private static readonly StringFormat Format = new(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces };

    private static GraphicsPath Shape(string text, float x, float y, float size, float track, float squeeze)
    {
        var path = new GraphicsPath(FillMode.Winding);
        using var family = GameFont.Family();
        var style = family.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
        float em = size / Cap, ascent = em * family.GetCellAscent(style) / family.GetEmHeight(style), top = y + size - ascent;
        if (track == 0) path.AddString(text, family, (int)style, em, new PointF(x, top), Format);
        else
        {
            using var probe = new Bitmap(1, 1); using var pg = Graphics.FromImage(probe); using var font = new Font(family, em, style, GraphicsUnit.Pixel);
            float at = x; foreach (var c in text) { path.AddString(c.ToString(), family, (int)style, em, new PointF(at, top), Format); at += pg.MeasureString(c.ToString(), font, PointF.Empty, Format).Width + track; }
        }
        if (squeeze != 1) { using var m = new Matrix(); m.Translate(x, 0); m.Scale(squeeze, 1); m.Translate(-x, 0); path.Transform(m); }
        return path;
    }

    /// <summary>Width of the text without the effects.</summary>
    public static float Measure(string text, float size, float track = 0, float squeeze = 1)
    {
        using var probe = new Bitmap(1, 1); using var g = Graphics.FromImage(probe);
        using var family = GameFont.Family(); var style = family.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
        using var font = new Font(family, size / Cap, style, GraphicsUnit.Pixel);
        return (g.MeasureString(text, font, PointF.Empty, Format).Width + Math.Max(0, text.Length - 1) * track) * squeeze;
    }

    public static void Draw(Graphics g, string text, float x, float y, float size, Color colour, bool outline, bool shadow, Color? glow, float track = 0, float squeeze = 1, Color? edge = null)
    {
        var mode = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Shape(text, x, y, size, track, squeeze);
        void Wide(GraphicsPath p, float width, Color c) { using var pen = new Pen(c, width) { LineJoin = LineJoin.Round }; g.DrawPath(pen, p); }
        if (glow is { } lit) foreach (var (w, a) in new[] { (0.95f, 28), (0.65f, 55), (0.42f, 100) }) Wide(path, size * w, Color.FromArgb(a, lit));
        if (shadow)
        {
            using var under = (GraphicsPath)path.Clone(); using var m = new Matrix(); m.Translate(0, size * 0.2f); under.Transform(m);
            Wide(under, size * 0.36f, Color.FromArgb(70, 0, 0, 0)); Wide(under, size * 0.2f, Color.FromArgb(120, 0, 0, 0));
            using var fill = new SolidBrush(Color.FromArgb(150, 0, 0, 0)); g.FillPath(fill, under);
        }
        if (outline) Wide(path, size * 0.3f, edge ?? ColorTranslator.FromHtml(Dark));
        using (var brush = new SolidBrush(colour)) g.FillPath(brush, path);
        g.SmoothingMode = mode;
    }

    /// <summary>The runs of a value: the plain number before "[" and the bracket part; without brackets the signs are left out.</summary>
    public static List<(string Text, bool Head)> Runs(string text, bool brackets)
    {
        int cut = text.IndexOf('['); string tail = cut > 0 ? text[cut..] : text; if (!brackets) tail = tail.Replace("[", "").Replace("]", "");
        var runs = new List<(string, bool)>(); if (cut > 0) runs.Add((text[..cut], true)); if (tail.Length > 0) runs.Add((tail, false)); return runs;
    }

    private static double GapOf(VitalsLook look, double track) => (look.TextFont == "game" ? 3 : look.TextFont == "bar" ? 1 : 2) + track;

    /// <summary>Width in the status bar's digits at scale 1: neighbours share one edge pixel (web barWidth).</summary>
    public static double BarWidth(string text, double track)
    {
        double w = 0; int n = 0; foreach (var c in text) { int gw = GameFonts.Measure(c.ToString(), "mainbar-exp", 1).Width; if (gw > 0) { w += gw - 1; n++; } }
        return n > 0 ? w + 1 + (n - 1) * track : 0;
    }

    /// <summary>The status bar's digits, their top at y; colourOf gives each sign's colour (web drawBarText). Returns the width.</summary>
    public static double DrawBar(Graphics g, string text, double x, double y, double s, Func<char, Color> colourOf, double track, bool edge)
    {
        double at = x;
        foreach (var c in text)
        {
            int gw = GameFonts.Measure(c.ToString(), "mainbar-exp", 1).Width; if (gw == 0) continue;
            GameFonts.Draw(g, c.ToString(), "mainbar-exp", at, y - s, s, colourOf(c), 0, edge ? FontTint.Multiply : FontTint.Ink);
            at += (gw - 1 + track) * s;
        }
        return BarWidth(text, track) * s;
    }

    /// <summary>Width of a value or percent at scale 1.</summary>
    public static double Width(List<(string Text, bool Head)> runs, VitalsLook look, double track)
    {
        double one(string t) => look.TextFont == "bar" ? BarWidth(t, track) : look.TextFont == "pixel" ? GameFonts.Measure(t, "statusbar-gauge", 1, track).Width : Measure(t, 70, (float)track * 10) / 10.0;
        return runs.Sum(r => one(r.Text)) + Math.Max(0, runs.Count - 1) * GapOf(look, track);
    }
}
