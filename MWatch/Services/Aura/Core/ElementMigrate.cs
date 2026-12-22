using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MWatch.Aura;

/// <summary>
/// v3 to v4 migration (port of formulas/overlay-v4-migrate.mjs migrateV3toV4; vectors overlay-v4-migration-vectors.json). Used when the hub only serves v3
/// (GET ?v=3): the v3 document becomes a v4 JSON object that <see cref="ElementDoc.FromJson"/> reads. Pure.
/// </summary>
public static partial class ElementMigrate
{
    private static readonly string[] Anchors = ["top-left", "top-center", "top-right", "middle-left", "middle-center", "middle-right", "bottom-left", "bottom-center", "bottom-right"];
    private static readonly double[] AtXy = [-50, 0, 50];
    private static readonly Dictionary<string, string> TokenRows = new() { ["perhour"] = "perhour", ["eta"] = "ttl", ["map"] = "map" };
    private static readonly Dictionary<string, string> StatRows = new() { ["perhour"] = "perhour", ["eta"] = "ttl", ["gained"] = "gained", ["remaining"] = "left" };
    private static double R2(double n) => Math.Floor(n * 100 + 0.5) / 100;
    private static int Bucket(double n) => n < -25 ? 0 : n > 25 ? 2 : 1;
    [GeneratedRegex(@"\{(\w+)\}")] private static partial Regex Token();

    /// <summary>Offset from the icon centre (% of icon) to the nearest of 9 points on the icon plus the rest.</summary>
    public static (string At, double Ox, double Oy) OffsetToAt(double cx, double cy)
    {
        int c = Bucket(cx), r = Bucket(cy);
        return (Anchors[r * 3 + c], R2(cx - AtXy[c]), R2(cy - AtXy[r]));
    }

    private static double Nz(JsonElement e, string k, double d) => J.Num(e, k, d);
    private static JsonNode? Clone(JsonElement e) => JsonNode.Parse(e.GetRawText());
    private static string S(JsonElement e, string k, string d) => J.Str(e, k, d, 200);

    public static JsonObject? FromV3(string v3Json)
    {
        try { using var d = JsonDocument.Parse(v3Json); return d.RootElement.ValueKind == JsonValueKind.Object ? FromV3(d.RootElement) : null; }
        catch (JsonException) { return null; }
    }

    public static JsonObject FromV3(JsonElement v3)
    {
        var legacy = v3.TryGetProperty("legacy", out var lg) && lg.ValueKind == JsonValueKind.Object ? (JsonObject)Clone(lg)! : new JsonObject();
        var elements = new JsonArray(); var panels = new List<JsonObject>(); var panelAuras = new List<JsonElement>();
        if (v3.TryGetProperty("auras", out var auras) && auras.ValueKind == JsonValueKind.Array)
            foreach (var a in auras.EnumerateArray().Take(64))
            {
                var lay = J.Obj(a, "layout"); var eff = J.Obj(a, "effects"); string kind = S(a, "kind", "buff");
                var display = a.TryGetProperty("display", out var ds) && ds.ValueKind == JsonValueKind.Array ? ds.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Object && J.Bool(p, "on", true)).ToList() : [];
                var el = new JsonObject
                {
                    ["id"] = S(a, "id", "aura"), ["name"] = S(a, "name", "Aura"), ["on"] = J.Bool(a, "on", true),
                    ["place"] = new JsonObject { ["anchor"] = S(lay, "anchor", "top-right"), ["dx"] = Nz(lay, "dx", 0), ["dy"] = Nz(lay, "dy", 0) }, ["scale"] = Nz(lay, "scale", 1),
                    ["parts"] = Parts(display, eff), ["fx"] = Fx(eff),
                };
                if (kind is "buff" or "hp" or "mp" or "exp")
                {
                    var conds = a.TryGetProperty("conditions", out var cs) && cs.ValueKind == JsonValueKind.Array ? cs.EnumerateArray().ToList() : [];
                    var trig = J.Obj(a, "trigger").ValueKind == JsonValueKind.Object ? (JsonObject)Clone(J.Obj(a, "trigger"))! : new JsonObject();
                    trig.Remove("ref"); if (!trig.ContainsKey("source")) trig["source"] = kind;
                    var rep = J.Obj(a, "repeat");
                    el["kind"] = "alert"; el["group"] = "alerts"; el["trigger"] = trig;
                    el["only"] = new JsonArray(conds.Take(2).Select(c => Clone(c)).ToArray());
                    el["holdMs"] = Nz(a, "holdMs", 0); el["repeat"] = new JsonObject { ["everyMs"] = Nz(rep, "everyMs", 0), ["sound"] = J.Bool(rep, "sound", false) };
                    if (conds.Count > 2)
                    {
                        var dropped = legacy["droppedConditions"] as JsonObject ?? new JsonObject(); legacy["droppedConditions"] = dropped;
                        dropped[S(a, "id", "aura")] = new JsonArray(conds.Skip(2).Select(c => Clone(c)).ToArray());
                    }
                    elements.Add(el); continue;
                }
                var stats = display.Where(p => S(p, "type", "") == "bar").Select(p => S(p, "stat", "hp")).ToList();
                var tokens = display.Where(p => S(p, "type", "") == "text").SelectMany(p => Token().Matches(S(p, "text", "")).Select(m => m.Groups[1].Value)).ToList();
                var rows = new List<string>();
                void Row(string? r) { if (r is not null && !rows.Contains(r)) rows.Add(r); }
                foreach (var s in stats) Row(StatRows.GetValueOrDefault(s));
                foreach (var t in tokens) Row(TokenRows.GetValueOrDefault(t));
                if (kind == "map") Row("map"); if (kind == "session") Row("session");
                var bars = stats.Where(s => s is "hp" or "mp" or "exp").Distinct().ToList();
                string content = kind == "buff-row" ? "buffs" : bars.Count > 1 ? "bars" : bars.Count == 1 ? bars[0] + "-bar" : "info";
                el["kind"] = "panel"; el["group"] = "vitals"; el["content"] = content;
                el["info"] = new JsonObject { ["rows"] = new JsonArray(content == "buffs" ? [] : rows.Select(r => (JsonNode)r).ToArray()), ["labels"] = true };
                el["attach"] = new JsonObject { ["buffs"] = "off" };
                if (kind is "map" or "session")
                {
                    var tx = (el["parts"] as JsonObject)!["text"] as JsonObject ?? new JsonObject();
                    tx["on"] = true; tx["str"] = tx["str"]?.GetValue<string>() ?? ""; tx["font"] = S(eff, "font", "system"); tx["size"] = Nz(eff, "size", 4); tx["color"] = S(eff, "color", "#ffffff"); tx["weight"] = Nz(eff, "weight", 700); tx["at"] = "bottom-center";
                    ((JsonObject)el["parts"]!)["text"] = tx;
                }
                panels.Add(el); panelAuras.Add(a); elements.Add(el);
            }
        bool merged = panelAuras.Count > 1 && panelAuras.All(a => S(J.Obj(a, "layout"), "anchor", "") == S(J.Obj(panelAuras[0], "layout"), "anchor", "") && Nz(J.Obj(a, "layout"), "dx", 0) == Nz(J.Obj(panelAuras[0], "layout"), "dx", 0) && Nz(J.Obj(a, "layout"), "dy", 0) == Nz(J.Obj(panelAuras[0], "layout"), "dy", 0));
        JsonObject vp = panels.Count > 0 ? (JsonObject)panels[0]["place"]!.DeepClone() : new JsonObject { ["anchor"] = "bottom-center", ["dx"] = 0, ["dy"] = 0 };
        var groups = new JsonArray
        {
            new JsonObject { ["id"] = "alerts", ["name"] = "Alerts", ["mode"] = "individual", ["place"] = new JsonObject { ["anchor"] = "top-right", ["dx"] = 0, ["dy"] = 0 } },
            new JsonObject { ["id"] = "vitals", ["name"] = "Vitals", ["mode"] = merged ? "merged" : "individual", ["place"] = vp, ["flow"] = "column", ["gap"] = 1 },
        };
        var w = J.Obj(v3, "watch"); var wa = J.Obj(w, "area"); string wanchor = S(w, "anchor", "top-right");
        if (wanchor != "top-right") legacy["watchAnchor"] = wanchor;
        var def = new (string, double, double, double, double)[] { ("vitals", 30, 88, 40, 12), ("hp", 30, 92, 10, 6), ("mp", 42, 92, 10, 6), ("exp", 30, 88, 40, 3), ("map", 0, 0, 30, 8) };
        var areas = new JsonObject { ["buff"] = new JsonObject { ["x"] = Nz(wa, "x", 0), ["y"] = Nz(wa, "y", 0), ["w"] = Nz(wa, "w", 100), ["h"] = Nz(wa, "h", 100), ["mode"] = "pinned", ["lock"] = false } };
        foreach (var (n, x, y, ww, hh) in def) areas[n] = new JsonObject { ["x"] = x, ["y"] = y, ["w"] = ww, ["h"] = hh, ["mode"] = "auto", ["lock"] = false };
        double fps = Nz(v3, "parseFps", 0);
        var doc = new JsonObject
        {
            ["v"] = 4, ["rev"] = Nz(v3, "rev", 0), ["parseFps"] = fps < 10 ? 0 : Math.Min(30, Math.Round(fps)),
            ["screen"] = v3.TryGetProperty("screen", out var scr) ? Clone(scr) : new JsonObject(), ["watch"] = new JsonObject { ["areas"] = areas, ["iconPx"] = Nz(w, "iconPx", 32) },
            ["groups"] = groups, ["elements"] = elements,
        };
        if (legacy.Count > 0) doc["legacy"] = legacy;
        foreach (var pn in panels) ElementPanel.Normalize(pn);
        return doc;
    }

    /// <summary>The v3 document as ONE configurable panel (what the hub's v4 writer does): migrate, then merge the panels.</summary>
    public static JsonObject? FromV3Merged(string v3Json) => FromV3(v3Json) is { } d ? ElementPanel.Merge(d) : null;

    private static JsonObject Parts(List<JsonElement> d, JsonElement e)
    {
        var parts = new JsonObject();
        JsonElement? Find(string t, Func<JsonElement, bool>? f = null) { foreach (var p in d) if (S(p, "type", "") == t && (f?.Invoke(p) ?? true)) return p; return null; }
        var icon = Find("icon"); var key = Find("key"); var text = Find("text"); var bar = Find("bar", p => S(p, "stat", "") is "hp" or "mp" or "exp");
        if (icon is { } ic) parts["icon"] = new JsonObject { ["on"] = true, ["size"] = Nz(ic, "h", Nz(ic, "w", 4)), ["at"] = "middle-center" };
        if (key is { } ky) { var (at, ox, oy) = OffsetToAt(Nz(ky, "across", 0) + Nz(ky, "dx", 0), Nz(ky, "down", 0) + Nz(ky, "dy", 0)); parts["key"] = new JsonObject { ["on"] = true, ["size"] = Nz(ky, "w", 45), ["match"] = false, ["at"] = at, ["ox"] = ox, ["oy"] = oy }; }
        if (text is { } tx)
        {
            var (at, ox, oy) = OffsetToAt(Nz(tx, "across", 0) + Nz(tx, "dx", 0), Nz(tx, "down", 0) + Nz(tx, "dy", 0)); string eff = S(e, "effect", "outline"), font = S(e, "font", "system");
            parts["text"] = new JsonObject
            {
                ["on"] = true, ["str"] = S(tx, "text", ""), ["font"] = font == "maple" ? "maple-game" : font, ["size"] = Nz(e, "size", 4), ["color"] = S(e, "color", "#ffffff"), ["weight"] = Nz(e, "weight", 700),
                ["edge"] = eff is "outline" or "double" ? "outline" : eff is "shadow" or "3d" ? "shadow" : "none", ["edgeColor"] = S(e, "effectColor", "#000000"), ["at"] = at, ["ox"] = ox, ["oy"] = oy,
            };
        }
        if (bar is { } br) parts["bar"] = new JsonObject { ["on"] = true, ["stat"] = S(br, "stat", "hp"), ["style"] = S(br, "style", "game"), ["w"] = br.TryGetProperty("w", out var bw) ? Clone(bw) : "auto", ["h"] = br.TryGetProperty("h", out var bh) ? Clone(bh) : "auto" };
        return parts;
    }

    private static JsonObject Fx(JsonElement e)
    {
        string eff = S(e, "effect", "outline"); bool glow = eff is "glow" or "neon"; double w = Nz(e, "effectW", 2);
        string an = S(e, "anim", "none"); string[] ok = ["none", "bob", "pulse", "blink", "shake", "slide"];
        return new JsonObject
        {
            ["glow"] = new JsonObject { ["on"] = glow, ["color"] = S(e, "effectColor", "#000000"), ["strength"] = Math.Clamp(Math.Min(100, 30 + w * 10), 0, 100) },
            ["outline"] = new JsonObject { ["on"] = false, ["color"] = "#000000", ["width"] = 2 }, ["opacity"] = Math.Clamp(Nz(e, "opacity", 1), 0, 1),
            ["anim"] = new JsonObject
            {
                ["start"] = new JsonObject { ["kind"] = "none", ["ms"] = 200 },
                ["main"] = new JsonObject { ["kind"] = Array.IndexOf(ok, an) >= 0 ? an : "none", ["speed"] = Math.Clamp(Nz(e, "speed", 1), 0.1, 10), ["intensity"] = 50 },
                ["finish"] = new JsonObject { ["kind"] = "none", ["ms"] = 200 },
            },
        };
    }
}
