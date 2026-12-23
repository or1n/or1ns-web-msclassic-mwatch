using System.Text.Json;

namespace MWatch.Aura;

public enum AuraKind { Buff, Hp, Mp, Exp, Readout, Map, Session, BuffRow }
public enum When { Always, Ends, Active, MissingFor, Below, Above, Changes, LevelUp, PerHourBelow, Is, Contains, Running, Paused, TtlBelow, LeftBelow }
public enum SessionState { None, Running, Paused, Stopped, Other }

/// <summary>Look of one aura (stored shape, formulas/overlay-v3.mjs normalizeEffects). Opacity 0..1, Size is % of the screen height (up to 12) or px at the design height.</summary>
public sealed record Effects(string Font, int Weight, bool Italic, double Size, string Color, double Opacity, string Effect, string EffectColor, double EffectW, string Anim, double Speed);
/// <summary>One display part. W and H are NaN when "auto".</summary>
public sealed record Part(string Type, bool On, bool ToAura, double Across, double Down, double Dx, double Dy, double W, double H, string Text, string Stat, string Style, VitalsLook? Look = null);
public sealed record Trigger(When When, int BuffId, double Secs, double Pct, double Hyst, double Value, string NameNorm);
/// <summary>An extra AND condition. Num is NaN for text values.</summary>
public sealed record Condition(string Source, string Op, double Num, string Str, string StrNorm, int BuffId, SessionState Session, string Field = "pct");
public sealed record LayoutSpec(int Anchor, double Dx, double Dy, double W, double H, double Scale, string Flow, double Gap, int Rows);
public sealed record Aura(string Id, string Name, bool On, AuraKind Kind, Trigger Trigger, Condition[] Conditions, int HoldMs, Part[] Parts, LayoutSpec Layout, Effects Effects, int RepeatMs, bool RepeatSound)
{
    public bool IsAnimated => Effects.Anim != "none";
}
public sealed record WatchSpec(Box Area, int Anchor, int IconPx);

/// <summary>The overlay document v3 (GET /api/overlay): one document, many auras. Parsed defensively; the hub already clamps everything.</summary>
public sealed record AuraDoc(int Rev, int ParseFps, int RefW, int RefH, WatchSpec Watch, Effects Defaults, Aura[] Auras)
{
    public const int MaxAuras = 64, MaxParts = 6, MaxConditions = 4;

    /// <summary>Parses a v3 document; null when the text is not JSON, not an object, or not v3 (the caller then asks for ?v=2).</summary>
    public static AuraDoc? Parse(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            var r = d.RootElement;
            if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("v", out var v) || v.ValueKind != JsonValueKind.Number || v.GetInt32() != 3) return null;
            var scr = Obj(r, "screen"); var rf = Obj(scr, "ref"); var w = Obj(r, "watch"); var ar = Obj(w, "area");
            var defaults = ParseEffects(Obj(Obj(r, "defaults"), "effects"), null);
            var list = new List<Aura>();
            if (r.TryGetProperty("auras", out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var a in arr.EnumerateArray()) { if (list.Count >= MaxAuras) break; if (a.ValueKind == JsonValueKind.Object) list.Add(ParseAura(a, list.Count, defaults)); }
            return new AuraDoc((int)N(r, "rev", 0), (int)N(r, "parseFps", 0), (int)N(rf, "w", 1920), (int)N(rf, "h", 1080),
                new WatchSpec(new Box(N(ar, "x", 0), N(ar, "y", 0), N(ar, "w", 100), N(ar, "h", 100)), AnchorBox.Index(S(w, "anchor", "top-right")), (int)N(w, "iconPx", 32)), defaults, [.. list]);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException) { return null; }
    }

    private static JsonElement Obj(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Object ? v : default;
    private static double N(JsonElement e, string k, double d) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && double.IsFinite(v.GetDouble()) ? v.GetDouble() : d;
    /// <summary>A size that may be "auto" (NaN).</summary>
    private static double Auto(JsonElement e, string k) => N(e, k, double.NaN);
    private static string S(JsonElement e, string k, string d) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? d : d;
    private static bool B(JsonElement e, string k, bool d) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : d;
    private static int Id(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? (int)v.GetDouble() : -1;   // "any" or missing is -1

    /// <summary>Text size is ALWAYS percent of the reference screen height, 0.5 to 30. An older stored value above 30 (a px guess) is divided by 10.8 once.</summary>
    /// <summary>Bar style: game, maple or plain; anything else is game (as formulas/overlay-v3.mjs).</summary>
    public static string BarStyle(string s) => s is "game" or "maple" or "plain" or "party" or "boss" or "gloss" or "cells" or "capsule" or "slots" or "scroll" or "bevel" or "neon" or "stat" or "knob" ? s : "game";
    public static double SizePct(double v) => Math.Clamp(v > 30 ? v / 10.8 : v, 0.5, 30);

    private static Effects ParseEffects(JsonElement e, Effects? basis)
    {
        var b = basis ?? new Effects("system", 700, false, 32, "#ffffff", 1, "outline", "#000000", 2, "none", 1);
        return new Effects(S(e, "font", b.Font), (int)N(e, "weight", b.Weight), B(e, "italic", b.Italic), SizePct(N(e, "size", b.Size)), S(e, "color", b.Color), N(e, "opacity", b.Opacity),
            S(e, "effect", b.Effect), S(e, "effectColor", b.EffectColor), N(e, "effectW", b.EffectW), S(e, "anim", b.Anim), Math.Max(0.1, N(e, "speed", b.Speed)));
    }

    private static Aura ParseAura(JsonElement a, int index, Effects defaults)
    {
        var kind = S(a, "kind", "buff") switch { "hp" => AuraKind.Hp, "mp" => AuraKind.Mp, "exp" => AuraKind.Exp, "readout" => AuraKind.Readout, "map" => AuraKind.Map, "session" => AuraKind.Session, "buff-row" => AuraKind.BuffRow, _ => AuraKind.Buff };
        var t = Obj(a, "trigger"); var l = Obj(a, "layout"); var rep = Obj(a, "repeat");
        string when = S(t, "when", "always");
        var trig = new Trigger(when switch
        {
            "ends" => When.Ends, "active" => When.Active, "missing-for" => When.MissingFor, "below" => When.Below, "above" => When.Above, "changes" => When.Changes, "level-up" => When.LevelUp,
            "perHour-below" => When.PerHourBelow, "is" => When.Is, "contains" => When.Contains, "running" => When.Running, "paused" => When.Paused, _ => When.Always,
        }, Id(t, "buffId"), N(t, "secs", 0), N(t, "pct", 30), N(t, "hyst", 2), N(t, "value", 0), Triggers.NormMap(S(t, "name", "")));
        var conds = new List<Condition>();
        if (a.TryGetProperty("conditions", out var cs) && cs.ValueKind == JsonValueKind.Array)
            foreach (var c in cs.EnumerateArray())
            {
                if (conds.Count >= MaxConditions || c.ValueKind != JsonValueKind.Object) break;
                string src = S(c, "source", "hp"), str = c.TryGetProperty("value", out var cv) && cv.ValueKind == JsonValueKind.String ? cv.GetString() ?? "" : "";
                double num = c.TryGetProperty("value", out var cn) && cn.ValueKind == JsonValueKind.Number ? cn.GetDouble() : double.NaN;
                conds.Add(new Condition(src, S(c, "op", "<"), num, str, Triggers.NormMap(str), double.IsNaN(num) ? (str == "any" ? -1 : int.TryParse(str, out var si) ? si : -2) : (int)num,
                    str switch { "running" => SessionState.Running, "paused" => SessionState.Paused, "stopped" => SessionState.Stopped, _ => SessionState.Other }));
            }
        var parts = new List<Part>();
        if (a.TryGetProperty("display", out var ds) && ds.ValueKind == JsonValueKind.Array)
            foreach (var p in ds.EnumerateArray())
                if (parts.Count < MaxParts && p.ValueKind == JsonValueKind.Object)
                    parts.Add(new Part(S(p, "type", "text"), B(p, "on", true), S(p, "anchorTo", "icon") == "aura", N(p, "across", 0), N(p, "down", 0), N(p, "dx", 0), N(p, "dy", 0), Auto(p, "w"), Auto(p, "h"),
                        S(p, "text", ""), S(p, "stat", "hp"), BarStyle(S(p, "style", "game")), VitalsLook.Normalize(p.TryGetProperty("look", out var lk) ? lk : a.TryGetProperty("look", out var alk) ? alk : null)));
        var lay = new LayoutSpec(AnchorBox.Index(S(l, "anchor", "top-right")), N(l, "dx", 0), N(l, "dy", 0), Auto(l, "w"), Auto(l, "h"), N(l, "scale", 1), S(l, "flow", "row"), N(l, "gap", 1), (int)N(l, "rows", 1));
        string id = S(a, "id", ""); if (id.Length == 0) id = $"aura-{index + 1}";
        return new Aura(id, S(a, "name", "Aura"), B(a, "on", true), kind, trig, [.. conds], (int)N(a, "holdMs", 0), [.. parts], lay, ParseEffects(Obj(a, "effects"), defaults), (int)N(rep, "everyMs", 0), B(rep, "sound", false));
    }
}
