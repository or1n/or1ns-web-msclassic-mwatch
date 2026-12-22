using System.Text.Json;

namespace MWatch.Aura;

/// <summary>The vitals bar look (element.look.*): options, presets and the pure layout of one bar block. Same as hub/formulas/vitals-look.mjs (options and presets in vitals-look.json), checked against vitals-look-vectors.json.</summary>
public sealed record VitalsLook(string Preset, bool Frame, bool Outline, string Gradient, string LabelPos, string ValuePos, string PercentPos, int LabelSize, int ValueSize, int BarHeight, int Gap, bool Stripes)
{
    public static readonly string[] Gradients = { "off", "panel", "top", "white" }, LabelPositions = { "inside", "above", "left", "hidden" }, ValuePositions = { "inside", "above", "right", "hidden" }, PercentPositions = { "inside", "top", "beside", "hidden" };
    public static readonly Dictionary<string, VitalsLook> Presets = new()
    {
        ["game"] = new("game", true, true, "panel", "above", "above", "hidden", 1, 1, 1, 1, true),
        ["white"] = new("white", true, true, "white", "above", "above", "hidden", 1, 1, 1, 1, true),
        ["compact"] = new("compact", false, false, "panel", "inside", "inside", "inside", 1, 1, 1, 1, true),
        ["minimal"] = new("minimal", false, false, "off", "hidden", "hidden", "inside", 1, 1, 1, 1, false),
        ["top-strip"] = new("top-strip", false, false, "top", "left", "right", "top", 1, 1, 1, 2, false),
        ["outline-only"] = new("outline-only", false, true, "off", "above", "above", "hidden", 1, 1, 1, 1, true),
    };
    public static VitalsLook Game => Presets["game"];

    private static bool Bool(JsonElement o, string n, bool d) => o.TryGetProperty(n, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : d;
    private static string Pick(JsonElement o, string n, string[] list, string d) => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String && list.Contains(v.GetString()) ? v.GetString()! : d;
    private static int Whole(JsonElement o, string n, int lo, int hi, int d) => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? (int)Math.Clamp(Math.Floor(v.GetDouble() + 0.5), lo, hi) : d;

    /// <summary>Any stored look (or none) to a full valid set; a known preset fills the fields the object leaves out.</summary>
    public static VitalsLook Normalize(JsonElement? raw)
    {
        if (raw is not { ValueKind: JsonValueKind.Object } o) return Game;
        string preset = Pick(o, "preset", new[] { "game", "white", "compact", "minimal", "top-strip", "outline-only", "custom" }, "game"), basis = Presets.ContainsKey(preset) ? preset : "game"; var b = Presets[basis];
        return new VitalsLook(preset, Bool(o, "frame", b.Frame), Bool(o, "outline", b.Outline), Pick(o, "gradient", Gradients, b.Gradient), Pick(o, "labelPos", LabelPositions, b.LabelPos), Pick(o, "valuePos", ValuePositions, b.ValuePos), Pick(o, "percentPos", PercentPositions, b.PercentPos),
            Whole(o, "labelSize", 1, 3, b.LabelSize), Whole(o, "valueSize", 1, 3, b.ValueSize), Whole(o, "barHeight", 1, 3, b.BarHeight), Whole(o, "gap", 0, 8, b.Gap), Bool(o, "stripes", b.Stripes));
    }

    public sealed record Item(double X, double Y, int S);
    public sealed record Block(double W, double H, double Pad, bool Panel, double GaugeX, double GaugeY, double GaugeW, double GaugeH, int GaugeS, Item? Label, Item? Value, Item? Percent);

    /// <summary>Where everything of one block goes in px relative to its top-left (as vitals-look.mjs layoutBlock); labelW, valueW, percentW are measured at scale k.</summary>
    public Block Layout(double w, int k, double labelW, double valueW, double percentW)
    {
        double gap = Gap * k, pad = Frame || Outline || Gradient != "off" ? 2 * k : 0, lh = 13.0 * k * LabelSize, vh = 7.0 * k * ValueSize, gh = 16.0 * k * BarHeight;
        bool hasL = LabelPos != "hidden", hasV = ValuePos != "hidden" && valueW > 0, hasP = PercentPos != "hidden" && percentW > 0;
        double lw = hasL ? labelW * LabelSize : 0, vw = hasV ? valueW * ValueSize : 0, pw = hasP ? percentW * ValueSize : 0;
        double topH = Math.Max(Math.Max(hasL && LabelPos == "above" ? lh : 0, hasV && ValuePos == "above" ? vh : 0), hasP && PercentPos == "top" ? vh : 0);
        double leftW = hasL && LabelPos == "left" ? lw + gap : 0, rightW = hasV && ValuePos == "right" ? vw + gap : 0, inner = Math.Max(0, w - 2 * pad), gx = pad + leftW, gw = Math.Max(0, inner - leftW - rightW), gy = pad + (topH > 0 ? topH + gap : 0);
        double Mid(double h) => gy + (gh - h) / 2; double inX = 3.0 * k;
        Item? label = null, value = null, percent = null;
        if (hasL) label = new Item(LabelPos == "inside" ? gx + inX : pad, LabelPos == "above" ? pad + (topH - lh) : Mid(lh), LabelSize);
        double labelEnd = hasL && LabelPos == "above" ? pad + lw + gap : pad, aboveY = pad + (topH - vh) - (hasL && LabelPos == "above" ? k : 0);
        if (hasV) value = ValuePos switch { "inside" => new Item(gx + gw - inX - vw - (hasP && PercentPos == "inside" ? pw + gap : 0), Mid(vh), ValueSize), "right" => new Item(gx + gw + gap, Mid(vh), ValueSize), _ => new Item(labelEnd, aboveY, ValueSize) };
        if (hasP) percent = PercentPos switch { "inside" => new Item(gx + gw - inX - pw, Mid(vh), ValueSize), "top" => new Item(pad + inner - pw, pad + (topH - vh), ValueSize), _ => new Item(value is null ? labelEnd : value.X + vw + gap, value?.Y ?? pad + (topH - vh), ValueSize) };
        return new Block(w, gy + gh + pad, pad, pad > 0 || Gradient != "off", gx, gy, gw, gh, k * BarHeight, label, value, percent);
    }
}
