using System.Text.Json;
using System.Text.Json.Nodes;

namespace MWatch.Aura;

/// <summary>Which blocks the ONE vitals panel shows.</summary>
public sealed record PanelShow(bool Hp, bool Mp, bool Exp, bool Details, bool Map, bool Buffs)
{
    public int BarCount => (Hp ? 1 : 0) + (Mp ? 1 : 0) + (Exp ? 1 : 0);
    public bool Any => Hp || Mp || Exp || Details || Map || Buffs;
    public bool AnyBesidesBuffs => Hp || Mp || Exp || Details || Map;
}
public sealed record PanelSpec(PanelShow Show, string[] Details, string BuffsAttach, string Order);

/// <summary>
/// The ONE configurable vitals panel (port of formulas/overlay-v4-panel.mjs): <c>show</c>, <c>details</c>, <c>buffsAttach</c>, <c>order</c>. Older documents
/// (content / info.rows / attach.buffs) are read through <see cref="ShowFrom"/>; <see cref="Mirrors"/> writes the old fields back. <see cref="Merge"/> ports mergePanels.
/// </summary>
public static class ElementPanel
{
    public static readonly string[] DetailRows = ["perhour", "gained", "levelups", "ttl", "left", "session"], AllRows = [.. DetailRows, "map"], Orders = ["bars-first", "details-first"], Attach = ["above", "below", "alone"];
    private static readonly string[] Contents = ["exp-bar", "hp-bar", "mp-bar", "bars", "info", "buffs"];

    private static string[] Uniq(JsonElement l, string[] ok)
    {
        var o = new List<string>();
        if (l.ValueKind == JsonValueKind.Array) foreach (var x in l.EnumerateArray()) if (x.ValueKind == JsonValueKind.String && Array.IndexOf(ok, x.GetString()) >= 0 && !o.Contains(x.GetString()!)) o.Add(x.GetString()!);
        return [.. o];
    }
    private static bool B(JsonElement o, string k, bool d) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : d;
    private static JsonElement P(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) ? v : default;
    private static string Pick(JsonElement o, string k, string[] list, string d) => P(o, k) is { ValueKind: JsonValueKind.String } s && Array.IndexOf(list, s.GetString()) >= 0 ? s.GetString()! : d;

    public static PanelSpec ShowFrom(JsonElement i)
    {
        string order = Pick(i, "order", Orders, "bars-first");
        if (P(i, "show") is { ValueKind: JsonValueKind.Object } s)
            return new PanelSpec(new PanelShow(B(s, "hp", true), B(s, "mp", true), B(s, "exp", true), B(s, "details", false), B(s, "map", false), B(s, "buffs", false)), Uniq(P(i, "details"), DetailRows), Pick(i, "buffsAttach", Attach, "above"), order);
        string c = Pick(i, "content", Contents, "bars"); var rows = Uniq(P(P(i, "info"), "rows"), AllRows); var details = rows.Where(r => r != "map").ToArray();
        string a = P(P(i, "attach"), "buffs") is { ValueKind: JsonValueKind.String } av ? av.GetString()! : "off"; bool map = rows.Contains("map");
        var show = new PanelShow(c is "hp-bar" or "bars", c is "mp-bar" or "bars", c is "exp-bar" or "bars", details.Length > 0, map, c == "buffs" || a != "off");
        if (c == "info" && !map && details.Length == 0) show = show with { Details = true };
        return new PanelSpec(show, details, c == "buffs" ? "alone" : a == "alone-top" ? "alone" : a == "below" ? "below" : "above", order);
    }

    /// <summary>The old fields derived: content, info rows, attach.buffs.</summary>
    public static (string Content, string[] Rows, string Attach) Mirrors(PanelSpec p)
    {
        int bars = p.Show.BarCount; bool others = p.Show.Details || p.Show.Map;
        string[] stats = [p.Show.Hp ? "hp" : "", p.Show.Mp ? "mp" : "", p.Show.Exp ? "exp" : ""]; string first = stats.First(s => s != "" || bars == 0);
        string content = bars > 1 ? "bars" : bars == 1 ? stats.First(s => s != "") + "-bar" : p.Show.Buffs && !others ? "buffs" : "info"; _ = first;
        var rows = new List<string>(); if (p.Show.Details) rows.AddRange(p.Details); if (p.Show.Map) rows.Add("map");
        return (content, [.. rows], p.Show.Buffs && (bars > 0 || others) ? (p.BuffsAttach == "alone" ? "alone-top" : p.BuffsAttach) : "off");
    }

    private static JsonElement El(JsonNode n) => JsonDocument.Parse(n.ToJsonString()).RootElement;

    /// <summary>Writes show, details, buffsAttach, order and the mirrors into a raw panel object (as normalizeV4 does).</summary>
    public static void Normalize(JsonObject panel)
    {
        var sp = ShowFrom(El(panel)); var (content, rows, attach) = Mirrors(sp);
        bool labels = !(panel["info"] is JsonObject io && io["labels"] is JsonValue lv && lv.TryGetValue<bool>(out var lb) && !lb);
        panel["show"] = new JsonObject { ["hp"] = sp.Show.Hp, ["mp"] = sp.Show.Mp, ["exp"] = sp.Show.Exp, ["details"] = sp.Show.Details, ["map"] = sp.Show.Map, ["buffs"] = sp.Show.Buffs };
        panel["details"] = new JsonArray(sp.Details.Select(d => (JsonNode)d).ToArray()); panel["buffsAttach"] = sp.BuffsAttach; panel["order"] = sp.Order;
        if (panel["look"] is not JsonObject) { var l = VitalsLook.Game; panel["look"] = new JsonObject { ["preset"] = l.Preset, ["frame"] = l.Frame, ["outline"] = l.Outline, ["gradient"] = l.Gradient, ["labelPos"] = l.LabelPos, ["valuePos"] = l.ValuePos, ["percentPos"] = l.PercentPos, ["labelSize"] = l.LabelSize, ["valueSize"] = l.ValueSize, ["barHeight"] = l.BarHeight, ["gap"] = l.Gap, ["stripes"] = l.Stripes }; }
        panel["content"] = content; panel["info"] = new JsonObject { ["rows"] = new JsonArray(rows.Select(r => (JsonNode)r).ToArray()), ["labels"] = labels }; panel["attach"] = new JsonObject { ["buffs"] = attach };
    }

    /// <summary>mergePanels: two or more panels become ONE at the first panel's place (show OR-ed, details joined in first-seen order, first look/place/group/order kept).</summary>
    public static JsonObject Merge(JsonObject doc)
    {
        if (doc["elements"] is not JsonArray els) return doc;
        var at = Enumerable.Range(0, els.Count).Where(i => els[i] is JsonObject o && o["kind"]?.GetValue<string>() == "panel").ToList();
        if (at.Count < 2) return doc;
        var ps = at.Select(i => (JsonObject)els[i]!).ToList(); var m = (JsonObject)ps[0].DeepClone();
        var show = new JsonObject(); foreach (var k in new[] { "hp", "mp", "exp", "details", "map", "buffs" }) show[k] = ps.Any(p => p["show"]?[k]?.GetValue<bool>() == true);
        m["show"] = show; var details = new List<string>();
        foreach (var p in ps) foreach (var r in (p["details"] as JsonArray) ?? []) if (r!.GetValue<string>() is { } s && !details.Contains(s)) details.Add(s);
        var parts = (JsonObject)m["parts"]!; foreach (var p in ps.Skip(1)) foreach (var kv in (JsonObject)p["parts"]!) if (!parts.ContainsKey(kv.Key)) parts[kv.Key] = kv.Value!.DeepClone();
        m["on"] = ps.Any(p => p["on"]?.GetValue<bool>() != false);
        m["buffsAttach"] = (ps.FirstOrDefault(p => p["show"]?["buffs"]?.GetValue<bool>() == true) ?? ps[0])["buffsAttach"]!.DeepClone();
        if (show["details"]!.GetValue<bool>() && details.Count == 0) details.Add("perhour");
        m["details"] = new JsonArray(details.Select(d => (JsonNode)d).ToArray()); Normalize(m);
        var outp = new JsonArray();
        for (int i = 0; i < els.Count; i++) { if (i == at[0]) outp.Add(m); else if (!at.Contains(i)) outp.Add(els[i]!.DeepClone()); }
        var res = (JsonObject)doc.DeepClone(); res["elements"] = outp; return res;
    }
}
