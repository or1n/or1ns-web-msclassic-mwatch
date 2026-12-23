using MWatch.Services;

namespace MWatch.Aura;

/// <summary>
/// Turns what MWatch already receives over the hub stream (page state: buffs; vitals: HP, MP, EXP, level, map; session: paused or running) into
/// <see cref="Readings"/> for the triggers. Writes under the engine's gate; each call is a handful of array stores (besides the parse of the vitals JSON).
/// </summary>
public sealed class ElementFeed(ElementEngine engine)
{
    /// <summary>The page's buffs as last reported (names, keys, pictures for {buff}, {key} and the icon).</summary>
    public volatile BuffInfo[] Buffs = [];
    public volatile VitalsReading? Vitals;
    /// <summary>Tick count when <see cref="Vitals"/> arrived (the session clock runs on between pushes while the session is running).</summary>
    public long VitalsAt;
    /// <summary>The page index of the buff that went from up to gone most recently (for an "any buff ends" aura), -1 when none.</summary>
    public int LastLost { get; private set; } = -1;

    /// <summary>Buff "up" is the page's status class "on"; the seconds left come from its text ("~12 s", "~3 min").</summary>
    public void OnState(PageState s)
    {
        var list = s.Buffs ?? [];
        Buffs = [.. list]; ReceivedAt = Environment.TickCount64;
        lock (engine.Gate)
        {
            var r = engine.R; int n = Math.Min(list.Count, Readings.MaxBuffs);
            for (int k = 0; k < n; k++)
            {
                var b = list[k]; bool on = b.Cls == "on";
                if (k < r.BuffCount && r.BuffId[k] == b.I && r.BuffOn[k] && !on) LastLost = b.I;
                r.BuffId[k] = b.I; r.BuffOn[k] = on; r.BuffRem[k] = on ? SecsLeft(b, 0) : double.NaN;
            }
            r.BuffCount = n; r.HasBuffs = s.Sharing && s.Buffs is not null;
            engine.Touch();
        }
    }

    /// <summary>"~12 s" gives 12, "~3 min" gives 180, anything else NaN. No allocation.</summary>
    /// <summary>When the page's last buff list arrived (Environment.TickCount64).</summary>
    public long ReceivedAt;
    /// <summary>Seconds left: the page's own number counted down since it arrived; its status words when it sends none.</summary>
    public static double SecsLeft(BuffInfo b, double sinceMs) => b.Left is { } l ? Math.Max(0, l - sinceMs / 1000) : SecsLeft(b.Status);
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

    public void OnVitals(string json)
    {
        var v = VitalsReading.Parse(json);
        if (v is null) return;
        Vitals = v.Live ? v : null; VitalsAt = Environment.TickCount64;
        lock (engine.Gate)
        {
            var r = engine.R; bool live = v.Live;
            r.HpPct = live && v.Hp is { } h ? h.Pct : double.NaN;
            r.MpPct = live && v.Mp is { } m ? m.Pct : double.NaN;
            r.ExpPct = live && v.ExpPct is { } e ? e : double.NaN;
            r.ExpPerHour = live && v.PerHour is { } ph ? ph : double.NaN;
            r.ExpLevel = live && v.Level is { } lv ? lv : double.NaN;
            r.ExpTtlSecs = live && v.EtaMs is { } eta ? eta / 1000 : double.NaN;
            r.ExpLeft = live && v.Remaining is { } left ? left : double.NaN;
            if (live && v.Map is { Length: > 0 } map) r.SetMap(map);
            if (v.SessionStateText is { } ss) r.Session = ss switch { "running" => SessionState.Running, "paused" => SessionState.Paused, "stopped" => SessionState.Stopped, _ => r.Session };
            else if (live && r.Session == SessionState.None) r.Session = SessionState.Running;
            engine.Touch();
        }
    }

    public void SetSession(bool paused)
    {
        lock (engine.Gate) { engine.R.Session = paused ? SessionState.Paused : SessionState.Running; engine.Touch(); }
    }
}
