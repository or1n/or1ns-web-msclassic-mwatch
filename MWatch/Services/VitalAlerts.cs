using System.Text.Json;

namespace MWatch.Services;

/// <summary>One gauge's alert as the web app saves it: below <c>Below</c> percent show the alert with the chosen picture and key hint.</summary>
public sealed record GaugeAlert(bool On, double Below, string? Icon, string? Key, string? Text);

/// <summary>
/// HP and MP alerts. They use the same alert window and key hint as a buff alert (AlertOverlay.Show with hold, AlertOverlay.Hide on recovery);
/// only the trigger differs: a reading under the threshold raises it, a reading above threshold + hysteresis clears it at once.
/// Config comes from the hub (api/alerts/hpmp, and the "hpmp" event when the web app saves). Readings come from the same vitals stream as the overlay.
/// </summary>
public sealed class VitalAlerts
{
    public const double Hysteresis = 3;   // percent points above the threshold before the alert goes away (no flicker at the edge)
    private readonly AlertOverlay _overlay;
    private readonly object _lock = new();
    private readonly Dictionary<string, bool> _active = new() { ["hp"] = false, ["mp"] = false };
    private readonly Dictionary<string, GaugeAlert> _cfg = new() { ["hp"] = new(false, 30, null, null, null), ["mp"] = new(false, 20, null, null, null) };

    public VitalAlerts(AlertOverlay overlay) => _overlay = overlay;

    /// <summary>The decision, pure so it can be tested: given the state and a percent, is the alert on afterwards?</summary>
    public static bool Decide(bool wasOn, double pct, double below) => wasOn ? pct <= below + Hysteresis : pct < below;

    public void SetConfig(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json); var r = d.RootElement;
            if (r.TryGetProperty("hpmp", out var inner)) r = inner;
            lock (_lock)
                foreach (var k in new[] { "hp", "mp" })
                {
                    if (!r.TryGetProperty(k, out var g) || g.ValueKind != JsonValueKind.Object) continue;
                    string? S(string n) => g.TryGetProperty(n, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind == JsonValueKind.Number ? v.GetRawText() : null : null;
                    bool on = g.TryGetProperty("on", out var o) ? o.ValueKind == JsonValueKind.True : g.TryGetProperty("enabled", out var e) && e.ValueKind == JsonValueKind.True;
                    double th = g.TryGetProperty("below", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetDouble() : g.TryGetProperty("threshold", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetDouble() : _cfg[k].Below;
                    var icon = S("icon") ?? (S("itemId") is { } id ? "/data/icons/game/" + id + ".png" : null);
                    _cfg[k] = new GaugeAlert(on, Math.Clamp(th, 1, 99), icon, S("key"), S("text"));
                    if (!on && _active[k]) { _active[k] = false; _overlay.Hide(Tag(k)); }
                }
        }
        catch (JsonException) { /* a malformed config keeps the old one */ }
    }

    private static string Tag(string k) => k.ToUpperInvariant();

    /// <summary>A new reading (raw JSON from the vitals stream).</summary>
    public void Push(string json)
    {
        var r = VitalsReading.Parse(json);
        if (r is null || !r.Live) return;
        Check("hp", r.Hp); Check("mp", r.Mp);
    }

    private void Check(string k, VitalsBar? bar)
    {
        if (bar is null) return;
        GaugeAlert c; bool was;
        lock (_lock) { c = _cfg[k]; was = _active[k]; }
        if (!c.On) return;
        bool now = Decide(was, bar.Pct, c.Below);
        if (now == was) return;
        lock (_lock) _active[k] = now;
        if (now) _overlay.Show(c.Text ?? $"Low {Tag(k)}", Tag(k), c.Icon, c.Key, hold: true);
        else _overlay.Hide(Tag(k));
    }
}
