using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MWatch.Aura;

/// <summary>The vitals panel look (element.look.*): options, presets and the pure layout of one bar block. Same as hub/formulas/vitals-look.mjs (options and presets in vitals-look.json), checked against vitals-look-vectors.json.</summary>
public sealed record VitalsLook(string Preset, bool Frame, bool Outline, string Gradient, string LabelPos, string ValuePos, string PercentPos,
    double LabelSize = 1, double ValueSize = 1, double BarHeight = 1, double Gap = 1, string Stripes = "soft", double RowPad = 0, double ColPad = 10,
    double BuffSize = 1.35, double BuffGap = 5, double BuffPad = 5, string BuffStyle = "plate", bool BuffBack = true,
    string MarkColor = "", string BuffAlign = "center", double BarPadX = 4, double BarPadY = 1, double CellPadX = 4, double CellPadY = 0,
    double LabelTrack = 0, double ValueTrack = 0, double PercentTrack = 0, double DetailTrack = 0, double BuffPadX = 3, double BuffPadY = 3, string Corners = "round", double BuffDistance = 11, bool BoxVitals = true, bool BoxDetails = true, bool BoxBuffs = true,
    string TextFont = "bar", string ValueColor = "", string PercentColor = "", double PercentSize = 1, bool Brackets = true, bool TextOutline = true, bool TextShadow = false, bool TextGlow = false, double SectionGap = 3)
{
    public static readonly string[] Gradients = ["off", "panel", "top", "white", "window", "minimap", "wood", "parchment", "lime", "rose", "dusk", "inventory", "equip", "stats", "options", "keyboard", "shop", "notice", "special", "beauty", "scroll", "book", "sticky", "tooltip", "wooden"], Aligns = ["left", "center", "right"], CornerStyles = ["round", "square"], Positions = ["above", "inside-left", "inside-center", "inside-right", "beside", "hidden"],
        StripeStyles = ["none", "soft", "line", "notch", "tick", "blocks"], BuffStyles = ["plate", "icon"], PresetNames = ["game", "white", "compact", "minimal", "top-strip", "outline-only", "custom"];
    public static readonly Dictionary<string, VitalsLook> Presets = new()
    {
        ["game"] = new("game", true, true, "panel", "above", "above", "hidden"),
        ["white"] = new("white", true, true, "white", "above", "above", "hidden"),
        ["compact"] = new("compact", false, false, "panel", "inside-left", "inside-right", "inside-right"),
        ["minimal"] = new("minimal", false, false, "off", "hidden", "hidden", "inside-right", Stripes: "none"),
        ["top-strip"] = new("top-strip", false, false, "top", "beside", "beside", "above", Gap: 2, Stripes: "none"),
        ["outline-only"] = new("outline-only", false, true, "off", "above", "above", "hidden"),
    };
    public static VitalsLook Game => Presets["game"];

    private static readonly Dictionary<(string, string), string> OldPos = new()
    {
        [("labelPos", "inside")] = "inside-left", [("labelPos", "left")] = "beside", [("valuePos", "inside")] = "inside-right", [("valuePos", "right")] = "beside",
        [("percentPos", "inside")] = "inside-right", [("percentPos", "top")] = "above",
    };

    private static JsonElement? Get(JsonElement o, string n) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(n, out var v) ? v : null;
    private static bool Bool(JsonElement o, string n, bool d) => Get(o, n) is { ValueKind: JsonValueKind.True or JsonValueKind.False } v ? v.GetBoolean() : d;
    /// <summary>A listed value; old stored values (inside / left / right / top, stripes true / false) are upgraded first.</summary>
    private static string Pick(JsonElement o, string n, string[] list, string d)
    {
        var v = Get(o, n);
        string? s = v is { ValueKind: JsonValueKind.String } t ? t.GetString() : n == "stripes" && v is { ValueKind: JsonValueKind.True or JsonValueKind.False } b ? b.GetBoolean() ? "soft" : "none" : null;
        if (s is not null && OldPos.TryGetValue((n, s), out var up)) s = up;
        return s is not null && list.Contains(s) ? s : d;
    }
    /// <summary>"" (the style's own marks) or a #rrggbb colour in lower case.</summary>
    private static string Hex(JsonElement o, string n, string d) =>
        Get(o, n) is { ValueKind: JsonValueKind.String } t && t.GetString() is { } s && (s.Length == 0 || s.Length == 7 && s[0] == '#' && s.Skip(1).All(Uri.IsHexDigit)) ? s.ToLowerInvariant() : d;
    public static double R2(double n) => Math.Floor(n * 100 + 0.5) / 100;
    /// <summary>A number (or numeric text) kept to 2 decimals and clamped.</summary>
    private static double Size(JsonElement o, string n, double lo, double hi, double d)
    {
        double x = Get(o, n) is { } v ? v.ValueKind == JsonValueKind.Number ? v.GetDouble() : v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var p) ? p : double.NaN : double.NaN;
        return double.IsFinite(x) ? R2(Math.Min(hi, Math.Max(lo, x))) : d;
    }

    /// <summary>Any stored look (or none) to a full valid set; a known preset fills the fields the object leaves out.</summary>
    public static VitalsLook Normalize(JsonElement? raw)
    {
        if (raw is not { ValueKind: JsonValueKind.Object } o) return Game;
        string preset = Pick(o, "preset", PresetNames, "game"); var b = Presets.GetValueOrDefault(preset) ?? Game;
        return new VitalsLook(preset, Bool(o, "frame", b.Frame), Bool(o, "outline", b.Outline), Pick(o, "gradient", Gradients, b.Gradient),
            Pick(o, "labelPos", Positions, b.LabelPos), Pick(o, "valuePos", Positions, b.ValuePos), Pick(o, "percentPos", Positions, b.PercentPos),
            Size(o, "labelSize", 0.5, 5, b.LabelSize), Size(o, "valueSize", 0.5, 5, b.ValueSize), Size(o, "barHeight", 0.5, 6, b.BarHeight), Size(o, "gap", 0, 100, b.Gap),
            Pick(o, "stripes", StripeStyles, b.Stripes), Size(o, "rowPad", 0, 60, b.RowPad), Size(o, "colPad", 0, 200, b.ColPad),
            Size(o, "buffSize", 0.5, 5, b.BuffSize), Size(o, "buffGap", 0, 100, b.BuffGap), Size(o, "buffPad", 0, 100, b.BuffPad), Pick(o, "buffStyle", BuffStyles, b.BuffStyle), Bool(o, "buffBack", b.BuffBack),
            Hex(o, "markColor", b.MarkColor), Pick(o, "buffAlign", Aligns, b.BuffAlign),
            Size(o, "barPadX", 0, 60, b.BarPadX), Size(o, "barPadY", -2, 60, b.BarPadY), Size(o, "cellPadX", 0, 60, b.CellPadX), Size(o, "cellPadY", -2, 40, b.CellPadY),
            Size(o, "labelTrack", -1, 12, b.LabelTrack), Size(o, "valueTrack", -1, 12, b.ValueTrack), Size(o, "percentTrack", -1, 12, b.PercentTrack), Size(o, "detailTrack", -1, 12, b.DetailTrack),
            Size(o, "buffPadX", 0, 40, b.BuffPadX), Size(o, "buffPadY", 0, 40, b.BuffPadY), Pick(o, "corners", CornerStyles, b.Corners), Size(o, "buffDistance", 0, 200, b.BuffDistance), Bool(o, "boxVitals", b.BoxVitals), Bool(o, "boxDetails", b.BoxDetails), Bool(o, "boxBuffs", b.BoxBuffs),
            Pick(o, "textFont", ["bar", "game", "pixel"], b.TextFont), Hex(o, "valueColor", b.ValueColor), Hex(o, "percentColor", b.PercentColor),
            Size(o, "percentSize", 0.5, 5, Size(o, "valueSize", 0.5, 5, b.ValueSize)), Bool(o, "brackets", b.Brackets), Bool(o, "textOutline", b.TextOutline), Bool(o, "textShadow", b.TextShadow), Bool(o, "textGlow", b.TextGlow), Size(o, "sectionGap", -2, 60, b.SectionGap));
    }

    /// <summary>The look as the stored object (field names of vitals-look.json).</summary>
    public JsonObject ToJson() => new()
    {
        ["sectionGap"] = SectionGap, ["textFont"] = TextFont, ["valueColor"] = ValueColor, ["percentColor"] = PercentColor, ["percentSize"] = PercentSize, ["brackets"] = Brackets,
        ["textOutline"] = TextOutline, ["textShadow"] = TextShadow, ["textGlow"] = TextGlow,
        ["preset"] = Preset, ["frame"] = Frame, ["outline"] = Outline, ["gradient"] = Gradient, ["labelPos"] = LabelPos, ["valuePos"] = ValuePos, ["percentPos"] = PercentPos,
        ["labelSize"] = LabelSize, ["valueSize"] = ValueSize, ["barHeight"] = BarHeight, ["gap"] = Gap, ["stripes"] = Stripes, ["rowPad"] = RowPad, ["colPad"] = ColPad,
        ["buffSize"] = BuffSize, ["buffGap"] = BuffGap, ["buffPad"] = BuffPad, ["buffStyle"] = BuffStyle, ["buffBack"] = BuffBack, ["markColor"] = MarkColor, ["buffAlign"] = BuffAlign, ["barPadX"] = BarPadX, ["barPadY"] = BarPadY, ["cellPadX"] = CellPadX, ["cellPadY"] = CellPadY, ["labelTrack"] = LabelTrack, ["valueTrack"] = ValueTrack, ["percentTrack"] = PercentTrack, ["detailTrack"] = DetailTrack, ["buffPadX"] = BuffPadX, ["buffPadY"] = BuffPadY, ["corners"] = Corners, ["buffDistance"] = BuffDistance, ["boxVitals"] = BoxVitals, ["boxDetails"] = BoxDetails, ["boxBuffs"] = BoxBuffs,
    };

    public const double LabelH = 13, ValueH = 7, GaugeH = 16, InsidePad = 7, InsideGap = 3;
    public sealed record Item(double X, double Y, double S);
    public sealed record Block(double W, double H, double Pad, bool Panel, double GaugeX, double GaugeY, double GaugeW, double GaugeH, double GaugeS, Item? Label, Item? Value, Item? Percent);
    private sealed class Part
    {
        public int N; public string Pos = ""; public double S, W, H, X, Y;
    }

    /// <summary>Where everything of one block goes in px relative to its top-left (as vitals-look.mjs layoutBlock); labelW, valueW, percentW are measured at scale k.</summary>
    public Block Layout(double w, double k, double labelW, double valueW, double percentW)
    {
        double gap = Gap * k, pad = Frame || Outline || Gradient != "off" ? 2 * k : 0, padX = pad + BarPadX * k, padY = pad + BarPadY * k, gh = GaugeH * k * BarHeight;
        var items = new List<Part>();
        foreach (var (n, iw, ih, s, pos) in new[] { (0, labelW, LabelH * k, LabelSize, LabelPos), (1, valueW, ValueH * k, ValueSize, ValuePos), (2, percentW, ValueH * k, PercentSize, PercentPos) })
            if (pos != "hidden" && iw > 0) items.Add(new Part { N = n, Pos = pos, S = s, W = iw * s, H = ih * s });
        List<Part> At(string pos) => [.. items.Where(i => i.Pos == pos)];
        static double Span(List<Part> l, double g) => l.Sum(i => i.W) + Math.Max(0, l.Count - 1) * g;
        var above = At("above"); var beside = At("beside"); double topH = above.Count > 0 ? above.Max(i => i.H) : 0;
        var left = beside.Where(i => i.N == 0).ToList(); var right = beside.Where(i => i.N != 0).ToList();
        double leftW = left.Count > 0 ? Span(left, gap) + gap : 0, rightW = right.Count > 0 ? Span(right, gap) + gap : 0, inner = Math.Max(0, w - 2 * padX);
        double gx = padX + leftW, gw = Math.Max(0, inner - leftW - rightW), gy = padY + (topH > 0 ? topH + gap : 0);
        double Mid(double h) => gy + (gh - h) / 2;
        static void Put(Part i, double x, double y) { i.X = x; i.Y = y; }
        // over the gauge: the name, the value right after it (its foot 1 px above the name's), the percent at the right end
        double x = padX;
        foreach (var i in above)
        {
            double foot = padY + topH - i.H - (i.N != 0 && above[0].N == 0 ? k : 0);
            if (i.N == 2) Put(i, padX + inner - i.W, padY + topH - i.H); else { Put(i, x, Math.Max(padY, foot)); x += i.W + gap; }
        }
        x = padX; foreach (var i in left) { Put(i, x, Mid(i.H)); x += i.W + gap; }
        x = gx + gw + gap; foreach (var i in right) { Put(i, x, Mid(i.H)); x += i.W + gap; }
        // on the gauge: three groups; all shrink alike when they are wider than the gauge
        var L = At("inside-left"); var C = At("inside-center"); var R = At("inside-right");
        var used = new[] { L, C, R }.Where(l => l.Count > 0).ToList();
        if (used.Count > 0)
        {
            double space = Math.Max(0, gw - 2 * InsidePad * k), g = InsideGap * k, gaps = (used.Count - 1) * g + used.Sum(l => (l.Count - 1) * g), texts = used.Sum(l => l.Sum(i => i.W));
            double fit = texts + gaps > space ? Math.Max(0, space - gaps) / texts : 1;
            foreach (var i in used.SelectMany(l => l)) { i.S *= fit; i.W *= fit; i.H *= fit; }
            double lw = Span(L, g), cw = Span(C, g), rw = Span(R, g), x0 = gx + InsidePad * k, x1 = gx + gw - InsidePad * k;
            double lo = x0 + (L.Count > 0 ? lw + g : 0), hi = x1 - (R.Count > 0 ? rw + g : 0) - cw, cx = Math.Max(lo, Math.Min(hi, gx + (gw - cw) / 2));
            foreach (var (list, start) in new[] { (L, x0), (C, cx), (R, x1 - rw) }) { double ix = start; foreach (var i in list) { Put(i, ix, Mid(i.H)); ix += i.W + g; } }
        }
        Item? Of(int n) => items.FirstOrDefault(i => i.N == n) is { } p ? new Item(p.X, p.Y, p.S) : null;
        return new Block(w, gy + gh + padY, pad, pad > 0 || Gradient != "off", gx, gy, gw, gh, k * BarHeight, Of(0), Of(1), Of(2));
    }
}
