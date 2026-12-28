using System.Text.Json;

namespace MWatch.Aura;

public sealed record Place(int Anchor, double Dx, double Dy);
public sealed record PartIcon(bool On, double Size, string Border, double Opacity, int At, double Ox, double Oy);
/// <summary>Size is NaN for "auto" (the key is as tall as the text line).</summary>
public sealed record PartKey(bool On, double Size, bool Match, string Style, string Color, int At, double Ox, double Oy);
public sealed record PartText(bool On, string Str, string Font, double Size, string Color, int Weight, string Edge, string EdgeColor, int At, double Ox, double Oy);
/// <summary>W and H are NaN for "auto". A bar has no part place in the document (the layout reads top-left, as the web reference does).</summary>
public sealed record PartBar(bool On, string Stat, string Style, double W, double H, bool ShowPercent, bool ShowValues, string Backdrop, VitalsLook? Look = null);
public sealed record Parts(PartIcon? Icon, PartKey? Key, PartText? Text, PartBar? Bar);
public sealed record AnimSpec(string StartKind, int StartMs, string MainKind, double Speed, double Intensity, string FinishKind, int FinishMs);
public sealed record Fx(bool GlowOn, string GlowColor, double GlowStrength, bool OutlineOn, string OutlineColor, double OutlineWidth, double Opacity, AnimSpec Anim);
public sealed record AlertTrigger(string Source, string When, int BuffId, double Secs, double Pct, double Hyst, double Value);
/// <summary>An "only when" row. Num is NaN for text values; Field is the EXP field (pct, perHour, ttlSecs, left).</summary>
public sealed record OnlyRow(string Source, string Op, double Num, string StrNorm, int BuffId, SessionState Session, string Field);

public sealed record Element(string Id, string Name, bool On, string Group, bool IsAlert, Place Place, double Scale, Parts Parts, Fx Fx,
    AlertTrigger? Trigger, OnlyRow[] Only, int HoldMs, int RepeatMs, bool RepeatSound, string Content, string[] InfoRows, bool InfoLabels, string AttachBuffs, VitalsLook? Look = null, PanelShow? Show = null, string[]? Details = null, string BuffsAttach = "above", string Order = "bars-first", ClockSpec? Clock = null, CoverSpec? Cover = null)
{
    /// <summary>The clock and the EXP cover are always there, with or without readings.</summary>
    public bool IsStatic => Clock is not null || Cover is not null;
    public bool IsPanel => !IsAlert && !IsStatic;
}
public sealed record Group(string Id, string Name, bool Merged, Place Place, string Flow, double Gap, int Rows);
public sealed record Area(double X, double Y, double W, double H, string Mode, bool Lock);

/// <summary>The overlay document v4 (docs/OVERLAY-UX.md section 12): groups of elements (alerts and panels), watch areas. Parsed with the same defaults and clamps as formulas/overlay-v4.mjs normalizeV4.</summary>
public sealed record ElementDoc(int Rev, int ParseFps, int RefW, int RefH, IReadOnlyDictionary<string, Area> Areas, int IconPx, Group[] Groups, Element[] Elements)
{
    /// <summary>Overlay-wide: MWatch's element windows are left out of screen captures (formulas/overlay-v4.mjs excludeCapture).</summary>
    public bool ExcludeCapture { get; init; }
    public const int MaxElements = 64, MaxGroups = 16, MaxOnly = 2;
    public static readonly string[] AreaNames = ["buff", "vitals", "hp", "mp", "exp", "map"];
    private static readonly Dictionary<string, Area> AreaDefaults = new()
    {
        ["buff"] = new(0, 0, 100, 100, "auto", false), ["vitals"] = new(30, 88, 40, 12, "auto", false), ["hp"] = new(30, 92, 10, 6, "auto", false),
        ["mp"] = new(42, 92, 10, 6, "auto", false), ["exp"] = new(30, 88, 40, 3, "auto", false), ["map"] = new(0, 0, 30, 8, "auto", false),
    };
    private static readonly string[] Fonts = ["system", "sans", "serif", "mono", "maple", "pixel", "impact", "rounded", "maple-game"];

    public Element? Find(string id) => Elements.FirstOrDefault(e => e.Id == id);
    public Group? GroupOf(Element e) => Groups.FirstOrDefault(g => g.Id == e.Group);

    /// <summary>Parses a document that says v:4; null when it is not JSON or not v4 (the caller then asks the hub for ?v=3 and migrates).</summary>
    public static ElementDoc? Parse(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            return d.RootElement.ValueKind == JsonValueKind.Object && J.Num(d.RootElement, "v", -1) == 4 ? FromJson(d.RootElement) : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException) { return null; }
    }

    /// <summary>Builds the typed document from a v4 object (no version check: the layout vectors carry only groups and elements).</summary>
    public static ElementDoc FromJson(JsonElement r)
    {
        var scr = J.Obj(J.Obj(r, "screen"), "ref"); var w = J.Obj(r, "watch"); var ar = J.Obj(w, "areas");
        var areas = new Dictionary<string, Area>();
        foreach (var n in AreaNames)
        {
            var a = J.Obj(ar, n); var df = AreaDefaults[n];
            areas[n] = new Area(J.Num(a, "x", 0, 100, df.X), J.Num(a, "y", 0, 100, df.Y), J.Num(a, "w", 0, 100, df.W), J.Num(a, "h", 0, 100, df.H), J.Pick(a, "mode", ["auto", "pinned"], "auto"), J.Bool(a, "lock", false));
        }
        var groups = new List<Group>();
        if (r.TryGetProperty("groups", out var gs) && gs.ValueKind == JsonValueKind.Array)
            foreach (var g in gs.EnumerateArray()) if (groups.Count < MaxGroups && g.ValueKind == JsonValueKind.Object) { var x = ParseGroup(g, groups.Count); if (groups.All(o => o.Id != x.Id)) groups.Add(x); }
        foreach (var (id, name, merged) in new[] { ("alerts", "Alerts", false), ("vitals", "Vitals", true) })
            if (groups.All(o => o.Id != id) && groups.Count < MaxGroups) groups.Add(new Group(id, name, merged, new Place(id == "vitals" ? 7 : 2, 0, id == "vitals" ? -1 : 0), "column", 1, 1));
        var els = new List<Element>();
        if (r.TryGetProperty("elements", out var es) && es.ValueKind == JsonValueKind.Array)
            foreach (var e in es.EnumerateArray())
            {
                if (els.Count >= MaxElements) break;
                if (e.ValueKind != JsonValueKind.Object) continue;
                var x = ParseElement(e, els.Count);
                if (els.Any(o => o.Id == x.Id)) { int k = els.Count + 1; while (els.Any(o => o.Id == $"element-{k}")) k++; x = x with { Id = $"element-{k}" }; }
                if (groups.All(o => o.Id != x.Group)) x = x with { Group = x.IsPanel ? "vitals" : "alerts" };
                els.Add(x);
            }
        return new ElementDoc((int)J.Num(r, "rev", 0, 1e9, 0), (int)J.Num(r, "parseFps", 0), (int)J.Num(scr, "w", 320, 7680, 1920), (int)J.Num(scr, "h", 240, 4320, 1080), areas, (int)J.Num(w, "iconPx", 8, 128, 32), [.. groups], [.. els])
            { ExcludeCapture = J.Bool(r, "excludeCapture", els.Any(e => e.Cover is { ExcludeCapture: true })) };
    }

    private static Place ParsePlace(JsonElement p, Place? def = null) => new(AnchorBox.Index(J.Str(p, "anchor", def is null ? "top-right" : AnchorBox.Names[def.Anchor], 20)), J.Num(p, "dx", -100, 100, def?.Dx ?? 0), J.Num(p, "dy", -100, 100, def?.Dy ?? 0));
    private static Group ParseGroup(JsonElement g, int i)
    {
        string id = J.Id(g, $"group-{i + 1}");
        return new Group(id, J.Str(g, "name", "Group", 40), J.Pick(g, "mode", ["individual", "merged"], "individual") == "merged", ParsePlace(J.Obj(g, "place")), J.Pick(g, "flow", ["row", "column", "grid"], "row"), J.Num(g, "gap", 0, 50, 1), (int)Math.Round(J.Num(g, "rows", 1, 12, 1)));
    }
    private static int At(JsonElement c, int def) => c.ValueKind == JsonValueKind.Object && c.TryGetProperty("at", out var v) && v.ValueKind == JsonValueKind.String && Array.IndexOf(AnchorBox.Names, v.GetString() == "middle-center" ? "center" : v.GetString()) is var k and >= 0 ? k : def;

    private static Element ParseElement(JsonElement e, int i)
    {
        string kind = J.Pick(e, "kind", ["alert", "panel", "clock", "cover"], "alert"); bool alert = kind == "alert", panel = kind == "panel";
        var p = J.Obj(e, "parts"); Parts parts = new(null, null, null, null);
        if (J.Obj(p, "icon") is { ValueKind: JsonValueKind.Object } ic)
            parts = parts with { Icon = new PartIcon(J.Bool(ic, "on", true), J.Num(ic, "size", 0.5, 50, 4), J.Pick(ic, "border", ["none", "thin", "buff-frame"], "none"), J.Num(ic, "opacity", 0, 1, 1), At(ic, 4), J.Num(ic, "ox", -500, 500, 0), J.Num(ic, "oy", -500, 500, 0)) };
        if (J.Obj(p, "key") is { ValueKind: JsonValueKind.Object } ky)
            parts = parts with { Key = new PartKey(J.Bool(ky, "on", true), J.IsAuto(ky, "size") ? double.NaN : J.Num(ky, "size", 5, 300, 45), J.Bool(ky, "match", false), J.Pick(ky, "style", ["keycap", "plain", "bracket"], "keycap"), J.Color(ky, "color", "#ffffff"), At(ky, 8), J.Num(ky, "ox", -500, 500, 0), J.Num(ky, "oy", -500, 500, 0)) };
        if (J.Obj(p, "text") is { ValueKind: JsonValueKind.Object } tx)
            parts = parts with { Text = new PartText(J.Bool(tx, "on", true), J.Str(tx, "str", alert ? "{buff} {key}" : "", 120), J.Pick(tx, "font", Fonts, "system"), TextSize(J.Num(tx, "size", double.NaN)), J.Color(tx, "color", "#ffffff"), (int)Math.Round(J.Num(tx, "weight", 100, 900, 700)),
                J.Pick(tx, "edge", ["none", "outline", "shadow"], "outline"), J.Color(tx, "edgeColor", "#000000"), At(tx, 7), J.Num(tx, "ox", -500, 500, 0), J.Num(tx, "oy", -500, 500, 0)) };
        if (J.Obj(p, "bar") is { ValueKind: JsonValueKind.Object } br)
            parts = parts with { Bar = new PartBar(J.Bool(br, "on", true), J.Pick(br, "stat", ["hp", "mp", "exp", "perhour", "eta", "gained", "remaining"], "hp"), J.Pick(br, "style", ["game", "maple", "plain", "party", "boss", "gloss", "cells", "capsule", "slots", "scroll", "bevel", "neon", "stat", "knob"], "game"), J.IsAuto(br, "w") ? double.NaN : J.Num(br, "w", 0.5, 100, double.NaN), J.IsAuto(br, "h") ? double.NaN : J.Num(br, "h", 0.5, 100, double.NaN), J.Bool(br, "showPercent", true), J.Bool(br, "showValues", false), J.Pick(br, "backdrop", ["game", "none"], "game"), br.TryGetProperty("look", out var bl) ? VitalsLook.Normalize(bl) : null) };
        var f = J.Obj(e, "fx"); var gl = J.Obj(f, "glow"); var ol = J.Obj(f, "outline"); var an = J.Obj(f, "anim"); var s = J.Obj(an, "start"); var m = J.Obj(an, "main"); var fi = J.Obj(an, "finish");
        var fx = new Fx(J.Bool(gl, "on", false), J.Color(gl, "color", "#ffd84a"), J.Num(gl, "strength", 0, 100, 50), J.Bool(ol, "on", false), J.Color(ol, "color", "#000000"), J.Num(ol, "width", 0, 20, 2), J.Num(f, "opacity", 0, 1, 1),
            new AnimSpec(J.Pick(s, "kind", ["none", "fade", "slide", "pop"], "none"), (int)Math.Round(J.Num(s, "ms", 0, 5000, 200)), J.Pick(m, "kind", ["none", "bob", "pulse", "blink", "shake", "slide"], "none"), J.Num(m, "speed", 0.1, 10, 1), J.Num(m, "intensity", 0, 100, 50),
                J.Pick(fi, "kind", ["none", "fade", "slide", "shrink"], "none"), (int)Math.Round(J.Num(fi, "ms", 0, 5000, 200))));
        AlertTrigger? trig = null; var only = new List<OnlyRow>();
        if (alert)
        {
            var t = J.Obj(e, "trigger"); string src = J.Pick(t, "source", ["buff", "hp", "mp", "exp"], "buff");
            string[] whens = src switch { "buff" => ["ends", "active", "missing-for"], "hp" or "mp" => ["below", "above", "changes"], _ => ["level-up", "perHour-below", "ttl-below", "left-below"] };
            trig = new AlertTrigger(src, J.Pick(t, "when", whens, whens[0]), J.BuffId(t, "buffId"), J.Num(t, "secs", 0, 3600, 0), J.Num(t, "pct", 0, 100, 30), J.Num(t, "hyst", 0, 50, 2), J.Num(t, "value", 0, 1e12, 0));
            if (e.TryGetProperty("only", out var os) && os.ValueKind == JsonValueKind.Array)
                foreach (var c in os.EnumerateArray()) if (only.Count < MaxOnly && c.ValueKind == JsonValueKind.Object) only.Add(ParseOnly(c));
        }
        var rep = J.Obj(e, "repeat"); var inf = J.Obj(e, "info"); var rows = new List<string>();
        if (inf.ValueKind == JsonValueKind.Object && inf.TryGetProperty("rows", out var rs) && rs.ValueKind == JsonValueKind.Array)
            foreach (var x in rs.EnumerateArray()) if (x.ValueKind == JsonValueKind.String && Array.IndexOf(InfoRowNames, x.GetString()) >= 0 && !rows.Contains(x.GetString()!)) rows.Add(x.GetString()!);
        // the vitals panel is 100 % solid and has no effects: opacity 1, no glow, outline or start / main / finish animation (alerts keep theirs)
        if (fx.Anim.MainKind != "none" && fx.Anim.Intensity <= 0) fx = fx with { Anim = fx.Anim with { Intensity = 50 } };   // a picked loop always moves (web loop())
        if (panel) fx = fx with { GlowOn = false, OutlineOn = false, Opacity = 1, Anim = fx.Anim with { StartKind = "none", MainKind = "none", FinishKind = "none" } };
        var spec = panel ? ElementPanel.ShowFrom(e) : null; var mir = spec is null ? default : ElementPanel.Mirrors(spec);
        return new Element(J.Id(e, $"element-{i + 1}"), J.Str(e, "name", "Element", 40), J.Bool(e, "on", true), J.Id(e, panel ? "vitals" : "alerts", "group"), alert, ParsePlace(J.Obj(e, "place")), J.Num(e, "scale", 0.1, 10, 1), parts, fx, trig, [.. only],
            (int)Math.Round(J.Num(e, "holdMs", 0, 600000, 0)), (int)Math.Round(J.Num(rep, "everyMs", 0, 600000, 0)), J.Bool(rep, "sound", false),
            panel ? mir.Content : "", panel ? mir.Rows : [], inf.ValueKind != JsonValueKind.Object || !inf.TryGetProperty("labels", out var lb) || lb.ValueKind != JsonValueKind.False, panel ? mir.Attach : "off", e.TryGetProperty("look", out var el) ? VitalsLook.Normalize(el) : null, spec?.Show, spec?.Details, spec?.BuffsAttach ?? "above", spec?.Order ?? "bars-first",
            kind == "clock" ? ParseClock(J.Obj(e, "clock")) : null, kind == "cover" ? ParseCover(J.Obj(e, "cover")) : null);
    }
    private static ClockSpec ParseClock(JsonElement c) => new(J.Pick(c, "source", ["local", "utc", "session"], "local"), J.Bool(c, "hour12", false), J.Bool(c, "seconds", false), J.Pick(c, "format", ["time", "date", "weekday", "custom"], "time"), J.Str(c, "pattern", "HH:mm", 40));
    private static CoverSpec ParseCover(JsonElement c)
    {
        var a = J.Obj(c, "at"); string img = J.Str(c, "image", "", 60001);
        if (img.Length > 60000 || !img.StartsWith("data:image/png;base64,", StringComparison.Ordinal)) img = "";
        var at = J.Num(a, "unit", 0) > 0 ? new CoverAt(J.Num(a, "x", 0, 1, 0), J.Num(a, "y", 0, 1, 0), J.Num(a, "unit", 0.0002, 0.05, 1.0 / 768), (int)Math.Round(J.Num(a, "split", 0, 120, 20)), J.Bool(a, "main", false)) : null;
        return new CoverSpec(J.Bool(c, "bar", true), J.Bool(c, "number", true), J.Bool(c, "percent", true), J.Pick(c, "fill", ["template", "image", "text"], "template"), img, J.Bool(c, "excludeCapture", true), J.Num(c, "geo", 0) == 2 ? (int)Math.Round(J.Num(c, "nx", -200, 200, 0)) : 0, J.Num(c, "geo", 0) == 2 ? (int)Math.Round(J.Num(c, "ny", -200, 200, 0)) : 0, at, J.Str(c, "fill", "game", 12) == "game" ? "empty" : J.Str(c, "template", "empty", 24));
    }
    public static readonly string[] InfoRowNames = ["perhour", "gained", "levelups", "ttl", "left", "session", "map"];

    /// <summary>Text size: percent of the screen height, 0.5 to 30; a stored value above 30 (an old px guess) is divided by 10.8 once.</summary>
    public static double TextSize(double v) => double.IsNaN(v) ? 4 : Math.Round(Math.Clamp(v > 30 ? v / 10.8 : v, 0.5, 30) * 100) / 100;

    private static OnlyRow ParseOnly(JsonElement c)
    {
        string src = J.Pick(c, "source", ["hp", "mp", "exp", "buff", "map", "session"], "hp"), str = c.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        double num = v.ValueKind == JsonValueKind.Number ? v.GetDouble() : double.NaN;
        string op = J.Str(c, "op", src is "map" or "session" ? "is" : "<", 12);
        return new OnlyRow(src, op, num, Triggers.NormMap(str), double.IsNaN(num) ? (str == "any" ? -1 : int.TryParse(str, out var si) ? si : -2) : (int)num,
            str switch { "running" => SessionState.Running, "paused" => SessionState.Paused, "stopped" => SessionState.Stopped, _ => SessionState.Other }, J.Pick(c, "field", ["pct", "perHour", "ttlSecs", "left"], "pct"));
    }
}

/// <summary>Small System.Text.Json readers: missing or mistyped values give the default; numbers are clamped like the hub's normalizer.</summary>
internal static class J
{
    public static JsonElement Obj(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Object ? v : default;
    public static double Num(JsonElement e, string k, double d) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && double.IsFinite(v.GetDouble()) ? v.GetDouble() : d;
    public static double Num(JsonElement e, string k, double lo, double hi, double d) { double n = Num(e, k, double.NaN); return double.IsNaN(n) ? d : Math.Clamp(n, lo, hi); }
    public static string Str(JsonElement e, string k, string d, int max) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? d) is var s && s.Length > max ? s[..max] : v.GetString() ?? d : d;
    public static bool Bool(JsonElement e, string k, bool d) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : d;
    public static string Pick(JsonElement e, string k, string[] ok, string d) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String && Array.IndexOf(ok, v.GetString()) >= 0 ? v.GetString()! : d;
    public static string Color(JsonElement e, string k, string d) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: 7 } s && s[0] == '#' && s[1..].All(char.IsAsciiHexDigit) ? s.ToLowerInvariant() : d;
    public static bool IsAuto(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() == "auto";
    /// <summary>An id of the form [a-z0-9-]{1,32}, else the default.</summary>
    public static string Id(JsonElement e, string d, string key = "id") => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 and <= 32 } s && s.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-') ? s : d;
    /// <summary>"any" or missing is -1.</summary>
    public static int BuffId(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? (int)Math.Clamp(Math.Round(v.GetDouble()), 0, 99999999) : -1;
}
