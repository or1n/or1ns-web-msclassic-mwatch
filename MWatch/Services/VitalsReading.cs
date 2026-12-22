using System.Globalization;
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
            // numbers or numeric strings, finite only; a stat that is null or missing stays null (only that stat shows "--")
            static double? N(JsonElement e, string k)
            {
                if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(k, out var v)) return null;
                double x; if (v.ValueKind == JsonValueKind.Number) x = v.GetDouble(); else if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var q)) x = q; else return null;
                return double.IsFinite(x) ? x : null;
            }
            VitalsBar? B(string k)
            {
                if (!r.TryGetProperty(k, out var b) || b.ValueKind != JsonValueKind.Object) return null;
                double? c = N(b, "cur"), m = N(b, "max"), p = N(b, "pct");
                if (c is null && m is null && p is null) return null;
                if (p is null && c is { } cc && m is { } mm && mm > 0) p = Math.Round(Math.Min(cc, mm) / mm * 1000) / 10;
                if (p is null) return null;
                return new VitalsBar(c ?? 0, m ?? 0, Math.Clamp(p.Value, 0, 100));
            }
            var exp = r.TryGetProperty("exp", out var e) ? e : default; var st = r.TryGetProperty("stats", out var s) ? s : default;
            return new VitalsReading(r.TryGetProperty("sharing", out var sh) && sh.ValueKind == JsonValueKind.True, (long)(N(r, "age") ?? -1), B("hp"), B("mp"), N(exp, "cur"), N(exp, "pct"),
                N(st, "perHour") ?? N(st, "perHourSession"), N(st, "etaMs"), N(st, "gained"), N(st, "remaining"), N(st, "levelUps"), N(st, "elapsedMs"), N(r, "level"), MapName(r), SessionOf(r, out var sm), sm);
        }
        catch (JsonException) { return null; }
    }
}
