using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace MWatch.Services;
/// <summary>One gauge: current, maximum and percent.</summary>
public sealed record VitalsBar(double Cur, double Max, double Pct);

/// <summary>What the Vitals web page reads from the game's status bar (the hub keeps the newest reading at /api/vitals/state).</summary>
public sealed record VitalsReading(bool Sharing, long AgeMs, VitalsBar? Hp, VitalsBar? Mp, double? ExpCur, double? ExpPct, double? PerHour, double? EtaMs, double? Gained, double? Remaining, double? LevelUps, double? ElapsedMs, double? Level = null, string? Map = null, string? SessionStateText = null, double? SessionMs = null)
{
    /// <summary>Fresh enough to draw: the page is sharing and sent something in the last 5 seconds.</summary>
    public bool Live => Sharing && AgeMs is >= 0 and < 5000 && (Hp is not null || Mp is not null || ExpCur is not null);

    /// <summary>The map name of the push: {map:{name,confidence}} (hub), or a plain string.</summary>
    private static string? MapName(JsonElement r) => r.TryGetProperty("map", out var m) ? m.ValueKind == JsonValueKind.String ? m.GetString() : m.ValueKind == JsonValueKind.Object && m.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null : null;
    /// <summary>{session:{state: running|paused|stopped, elapsedMs}} of the push.</summary>
    private static string? SessionOf(JsonElement r, out double? ms)
    {
        ms = null;
        if (!r.TryGetProperty("session", out var s) || s.ValueKind != JsonValueKind.Object) return null;
        if (s.TryGetProperty("elapsedMs", out var e) && e.ValueKind == JsonValueKind.Number) ms = e.GetDouble();
        return s.TryGetProperty("state", out var st) && st.ValueKind == JsonValueKind.String ? st.GetString() : null;
    }

    public static VitalsReading? Parse(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json); var r = d.RootElement;
            static double? N(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
            VitalsBar? B(string k) => r.TryGetProperty(k, out var b) && N(b, "cur") is { } c && N(b, "max") is { } m && N(b, "pct") is { } p ? new VitalsBar(c, m, p) : null;
            var exp = r.TryGetProperty("exp", out var e) ? e : default; var st = r.TryGetProperty("stats", out var s) ? s : default;
            return new VitalsReading(r.TryGetProperty("sharing", out var sh) && sh.ValueKind == JsonValueKind.True, (long)(N(r, "age") ?? -1), B("hp"), B("mp"), N(exp, "cur"), N(exp, "pct"),
                N(st, "perHour") ?? N(st, "perHourSession"), N(st, "etaMs"), N(st, "gained"), N(st, "remaining"), N(st, "levelUps"), N(st, "elapsedMs"), N(r, "level"), MapName(r), SessionOf(r, out var sm), sm);
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>One part of the overlay in real pixels of the game window (the hub does the layout maths: /api/vitals/layout).</summary>
internal sealed record HudCell(string Id, string Label, Rectangle R);
internal sealed record HudPart(string Id, Rectangle R, List<HudCell> Cells);
internal sealed record HudDesign(int Rev, string Style, int Opacity, double K, Rectangle? Panel, List<HudPart> Parts, Dictionary<string, string> BarText, int W, int H, int Level = 0, bool BuffShow = true, int BuffSize = 26, string BuffAnchor = "auto", double BuffDx = 0, double BuffDy = 0)
{
    public static HudDesign? Parse(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json); var root = d.RootElement;
            if (!root.TryGetProperty("layout", out var l) || !root.TryGetProperty("arranged", out var a) || a.ValueKind != JsonValueKind.Object) return null;
            static Rectangle Rect(JsonElement e) => new(e.GetProperty("x").GetInt32(), e.GetProperty("y").GetInt32(), e.GetProperty("w").GetInt32(), e.GetProperty("h").GetInt32());
            var parts = new List<HudPart>();
            foreach (var p in a.GetProperty("parts").EnumerateArray())
            {
                var cells = new List<HudCell>();
                if (p.TryGetProperty("cells", out var cs)) foreach (var c in cs.EnumerateArray()) cells.Add(new HudCell(c.GetProperty("id").GetString() ?? "", c.GetProperty("label").GetString() ?? "", Rect(c)));
                parts.Add(new HudPart(p.GetProperty("id").GetString() ?? "", Rect(p), cells));
            }
            var text = new Dictionary<string, string>();
            foreach (var id in new[] { "hp", "mp", "exp" }) text[id] = l.GetProperty("bars").GetProperty(id).GetProperty("text").GetString() ?? "both";
            var win = a.GetProperty("win");
            return new HudDesign(l.GetProperty("rev").GetInt32(), l.GetProperty("style").GetString() ?? "maple", (int)Math.Round(l.GetProperty("opacity").GetDouble()), a.GetProperty("scale").GetDouble(),
                a.TryGetProperty("panel", out var pn) && pn.ValueKind == JsonValueKind.Object ? Rect(pn) : null, parts, text, win.GetProperty("w").GetInt32(), win.GetProperty("h").GetInt32(), l.TryGetProperty("level", out var lvp) && lvp.ValueKind == JsonValueKind.Number ? lvp.GetInt32() : 0,
                !l.TryGetProperty("buffs", out var bf) || bf.ValueKind != JsonValueKind.Object || !bf.TryGetProperty("show", out var bs) || bs.ValueKind != JsonValueKind.False, bf.ValueKind == JsonValueKind.Object && bf.TryGetProperty("size", out var bz) && bz.ValueKind == JsonValueKind.Number ? bz.GetInt32() : 26,
                bf.ValueKind == JsonValueKind.Object && bf.TryGetProperty("anchor", out var ba) ? ba.GetString() ?? "auto" : "auto", bf.ValueKind == JsonValueKind.Object && bf.TryGetProperty("dx", out var bx) && bx.ValueKind == JsonValueKind.Number ? bx.GetDouble() : 0, bf.ValueKind == JsonValueKind.Object && bf.TryGetProperty("dy", out var by) && by.ValueKind == JsonValueKind.Number ? by.GetDouble() : 0);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }
}
