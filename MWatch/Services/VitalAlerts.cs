using MWatch.Aura;

namespace MWatch.Services;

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
    private readonly HpMpConfig _cfg = new();

    public VitalAlerts(AlertOverlay overlay) => _overlay = overlay;

    /// <summary>The decision, pure so it can be tested: given the state and a percent, is the alert on afterwards?</summary>
    public static bool Decide(bool wasOn, double pct, double below) => wasOn ? pct <= below + Hysteresis : pct < below;

    public void SetConfig(string json)
    {
        _cfg.Set(json);
        lock (_lock)
            foreach (var k in new[] { "hp", "mp" })
                if (!_cfg.Get(k).On && _active[k]) { _active[k] = false; _overlay.Hide(Tag(k)); }
    }

    /// <summary>Drops any raised alert (the element overlay takes over, or hands back).</summary>
    public void Reset()
    {
        lock (_lock)
            foreach (var k in new[] { "hp", "mp" })
                if (_active[k]) { _active[k] = false; _overlay.Hide(Tag(k)); }
    }

    private static string Tag(string k) => k.ToUpperInvariant();

    private long _liveAt;
    /// <summary>No reading for a while: a held alert goes.</summary>
    public void Expire(long now)
    {
        if (_liveAt == 0 || Freshness.Alive(_liveAt, now)) return;
        _liveAt = 0; Reset();
    }

    /// <summary>A new reading (raw JSON from the vitals stream).</summary>
    public void Push(string json)
    {
        var r = VitalsReading.Parse(json);
        if (r is null) return;
        if (!r.Live) { _liveAt = 0; Reset(); return; }
        _liveAt = Environment.TickCount64;
        Check("hp", r.Hp); Check("mp", r.Mp);
    }

    private void Check(string k, VitalsBar? bar)
    {
        if (bar is null) return;
        GaugeAlert c; bool was;
        c = _cfg.Get(k); lock (_lock) was = _active[k];
        if (!c.On) return;
        bool now = Decide(was, bar.Pct, c.Below);
        if (now == was) return;
        lock (_lock) _active[k] = now;
        if (now) _overlay.Show(c.Text ?? $"Low {Tag(k)}", Tag(k), c.Icon, c.Key, hold: true);
        else _overlay.Hide(Tag(k));
    }
}
