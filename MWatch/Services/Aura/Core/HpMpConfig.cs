using System.Text.Json;

namespace MWatch.Aura;

/// <summary>One gauge's alert as the web app saves it (/api/alerts/hpmp): threshold, potion picture, key to press, text.</summary>
public sealed record GaugeAlert(bool On, double Below, string? Icon, string? Key, string? Text);

/// <summary>What an HP or MP alert element shows: the potion picture, the key and the text chosen on the web page. Empty strings become null.</summary>
public sealed record GaugeLook(string? Icon, string? Key, string Text);

/// <summary>The hpmp config, read once and shared by the old alert window and the element overlay. Pure.</summary>
public sealed class HpMpConfig
{
    private readonly object _lock = new();
    private readonly Dictionary<string, GaugeAlert> _cfg = new() { ["hp"] = new(false, 30, null, null, null), ["mp"] = new(false, 20, null, null, null) };

    public GaugeAlert Get(string k) { lock (_lock) return _cfg[k]; }

    /// <summary>Reads {hp,mp} (or {hpmp:{hp,mp}}); a gauge that is absent keeps its value, a malformed document changes nothing.</summary>
    public void Set(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json); var r = d.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return;
            if (r.TryGetProperty("hpmp", out var inner) && inner.ValueKind == JsonValueKind.Object) r = inner;
            lock (_lock)
                foreach (var k in new[] { "hp", "mp" })
                {
                    if (!r.TryGetProperty(k, out var g) || g.ValueKind != JsonValueKind.Object) continue;
                    string? S(string n) => g.TryGetProperty(n, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind == JsonValueKind.Number ? v.GetRawText() : null : null;
                    bool on = g.TryGetProperty("on", out var o) ? o.ValueKind == JsonValueKind.True : g.TryGetProperty("enabled", out var e) && e.ValueKind == JsonValueKind.True;
                    double th = g.TryGetProperty("below", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetDouble() : g.TryGetProperty("threshold", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetDouble() : _cfg[k].Below;
                    var icon = S("icon"); if (string.IsNullOrEmpty(icon)) icon = S("itemId") is { } id && id != "0" ? "/data/icons/game/" + id + ".png" : null;
                    _cfg[k] = new GaugeAlert(on, Math.Clamp(th, 1, 99), icon, S("key"), S("text"));
                }
        }
        catch (JsonException) { /* a malformed config keeps the old one */ }
    }

    /// <summary>The look of an alert element with trigger source "hp" or "mp"; null for every other source (buff, exp).</summary>
    public GaugeLook? LookFor(string? source)
    {
        if (source is not ("hp" or "mp")) return null;
        var c = Get(source);
        return new GaugeLook(string.IsNullOrEmpty(c.Icon) ? null : c.Icon, c.Key == " " ? "Space" : string.IsNullOrEmpty(c.Key) ? null : c.Key, string.IsNullOrEmpty(c.Text) ? "Low " + source.ToUpperInvariant() : c.Text);
    }
}
