using MWatch.Services;

namespace MWatch.Aura;

/// <summary>
/// Turns what MWatch already receives over the hub stream (page state: buffs; vitals: HP, MP, EXP, level, map; session: paused or running) into
/// <see cref="Readings"/> for the triggers. Writes under the engine's gate; each call is a handful of array stores (besides the parse of the vitals JSON).
/// Readings expire: after <see cref="Freshness.MaxAgeMs"/> without a push, on "not sharing" and on a lost hub they are forgotten and their alerts go.
/// </summary>
public sealed class ElementFeed
{
    private readonly ElementEngine _engine;
    private long _stateAt, _vitalsLiveAt;
    private readonly VitalsHold _hold = new();

    public ElementFeed(ElementEngine engine) { _engine = engine; engine.Hidden = true; }

    /// <summary>The page's buffs as last reported (names, keys, pictures for {buff}, {key} and the icon).</summary>
    public volatile BuffInfo[] Buffs = [];
    public volatile VitalsReading? Vitals;
    /// <summary>Tick count when <see cref="Vitals"/> arrived (the session clock runs on between pushes while the session is running).</summary>
    public long VitalsAt;
    /// <summary>The page index of the buff that went from up to gone most recently (for an "any buff ends" aura), -1 when none.</summary>
    public int LastLost { get; private set; } = -1;
    /// <summary>When the page's last buff list arrived (Environment.TickCount64).</summary>
    public long ReceivedAt;

    /// <summary>Buff "up" is the page's status class "on"; the seconds left come from its text ("~12 s", "~3 min").</summary>
    public void OnState(PageState s) => OnState(s, Environment.TickCount64);

    public void OnState(PageState s, long now)
    {
        var list = s.Buffs ?? [];
        lock (_engine.Gate)
        {
            ReceivedAt = now;
            if (s.At == 0) return;   // the hub replaying its saved list after a reconnect: keep what is shown, stale data expires by itself
            if (!s.Sharing) { DropBuffs(); Update(); return; }   // At 0: the hub replays the saved list, no page is open
            // alerts are remembered by list position: a changed list (other preset, buffs added or moved) starts them again
            if (Buffs.Length > 0 && (Buffs.Length != list.Count() || Buffs.Zip(list).Any(p => p.First.I != p.Second.I || p.First.Name != p.Second.Name)))
                _engine.Forget(e => e.IsAlert && e.Trigger?.Source == "buff");
            Buffs = [.. list]; _stateAt = now;
            var r = _engine.R; int n = Math.Min(list.Count, Readings.MaxBuffs); bool changed = n != r.BuffCount || r.HasBuffs != (s.Buffs is not null) || _engine.Hidden;
            for (int k = 0; k < n; k++)
            {
                var b = list[k]; bool on = b.Cls == "on"; double rem = on ? SecsLeft(b, 0) : double.NaN;
                if (k < r.BuffCount && r.BuffId[k] == b.I && r.BuffOn[k] && !on) LastLost = b.I;
                changed |= r.BuffId[k] != b.I || r.BuffOn[k] != on || !r.BuffRem[k].Equals(rem);
                r.BuffId[k] = b.I; r.BuffOn[k] = on; r.BuffRem[k] = rem;
            }
            r.BuffCount = n; r.HasBuffs = s.Buffs is not null;
            _engine.Hidden = false;
            if (changed) _engine.Touch();
        }
    }

    /// <summary>Seconds left: the page's own number counted down since it arrived; its status words when it sends none.</summary>
    public static double SecsLeft(BuffInfo b, double sinceMs) => b.Left is { } l ? Math.Max(0, l - sinceMs / 1000) : SecsLeft(b.Status);
    /// <summary>"~12 s" gives 12, "~3 min" gives 180, anything else NaN. No allocation.</summary>
    public static double SecsLeft(string? status)
    {
        if (string.IsNullOrEmpty(status)) return double.NaN;
        var s = status.AsSpan(); int i = 0;
        while (i < s.Length && !char.IsAsciiDigit(s[i])) i++;
        int j = i; double v = 0;
        while (j < s.Length && char.IsAsciiDigit(s[j])) { v = v * 10 + (s[j] - '0'); j++; }
        if (j == i) return double.NaN;
        while (j < s.Length && s[j] == ' ') j++;
        if (s[j..].StartsWith("min", StringComparison.Ordinal)) return v * 60;
        return j < s.Length && s[j] == 's' ? v : double.NaN;
    }

    public void OnVitals(string json) => OnVitals(json, Environment.TickCount64);

    public void OnVitals(string json, long now)
    {
        var v = VitalsReading.Parse(json);
        if (v is null) return;
        lock (_engine.Gate)
        {
            var shown = _hold.Fill(v, now);   // drawn values; the triggers below read only what was really read
            if (!shown.Live) { DropVitals(); Update(); return; }
            var before = Vitals; Vitals = shown; VitalsAt = now; _vitalsLiveAt = now;
            var r = _engine.R; var session = r.Session; var map = r.Map;
            r.HpPct = v.Hp is { } h ? h.Pct : double.NaN;
            r.MpPct = v.Mp is { } m ? m.Pct : double.NaN;
            r.ExpPct = v.ExpPct is { } e ? e : double.NaN;
            r.ExpPerHour = v.PerHour is { } ph ? ph : double.NaN;
            r.ExpLevel = v.Level is { } lv ? lv : double.NaN;
            r.ExpTtlSecs = v.EtaMs is { } eta ? eta / 1000 : double.NaN;
            r.ExpLeft = v.Remaining is { } left ? left : double.NaN;
            if (v.Map is { Length: > 0 } named) r.SetMap(named);
            if (v.SessionStateText is { } ss) r.Session = ss switch { "running" => SessionState.Running, "paused" => SessionState.Paused, "stopped" => SessionState.Stopped, _ => r.Session };
            else if (r.Session == SessionState.None) r.Session = SessionState.Running;
            bool changed = _engine.Hidden || session != r.Session || map != r.Map || before is null || before with { AgeMs = shown.AgeMs } != shown;
            _engine.Hidden = false;
            if (changed) _engine.Touch();
        }
    }

    public void SetSession(bool paused)
    {
        lock (_engine.Gate) { _engine.R.Session = paused ? SessionState.Paused : SessionState.Running; _engine.Touch(); }
    }

    /// <summary>Called by the overlay's timer: readings older than the limit are dropped.</summary>
    public void Expire(long now)
    {
        lock (_engine.Gate)
        {
            bool drop = false;
            if (_stateAt != 0 && !Freshness.Alive(_stateAt, now)) { DropBuffs(); drop = true; }
            if (_vitalsLiveAt != 0 && !Freshness.Alive(_vitalsLiveAt, now)) { DropVitals(); drop = true; }
            if (drop) Update();
        }
    }

    /// <summary>The hub is gone: nothing it sent is true any more.</summary>
    public void Disconnect()
    {
        lock (_engine.Gate) { DropBuffs(); DropVitals(); Update(); }
    }

    // the three below are called under the engine's gate
    private void DropBuffs()
    {
        if (_stateAt == 0) return;
        _stateAt = 0; Buffs = []; LastLost = -1; _engine.R.BuffCount = 0; _engine.R.HasBuffs = false;
        _engine.Forget(e => e.IsAlert && e.Trigger?.Source == "buff");
    }
    private void DropVitals()
    {
        if (_vitalsLiveAt == 0) return;
        _vitalsLiveAt = 0; Vitals = null; var r = _engine.R;
        r.HpPct = r.MpPct = r.ExpPct = r.ExpPerHour = r.ExpLevel = r.ExpTtlSecs = r.ExpLeft = double.NaN;
        _engine.Forget(e => e.IsAlert && e.Trigger?.Source is "hp" or "mp" or "exp");
    }
    private void Update()
    {
        if (_stateAt == 0 && _vitalsLiveAt == 0) { _engine.Forget(_ => true); _engine.Hidden = true; }
        _engine.Touch();
    }
}
