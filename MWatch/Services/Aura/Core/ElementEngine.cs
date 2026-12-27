namespace MWatch.Aura;

/// <summary>
/// The document, the readings and the per-element trigger state (no drawing, no threads). Callers lock <see cref="Gate"/> around writes to <see cref="R"/>
/// and around <see cref="Evaluate"/>; Evaluate allocates nothing. Alerts use <see cref="Triggers"/> through a trigger-only view built once per document;
/// a panel is active whenever it is on. Elements that went inactive keep drawing until their finish animation is done (<see cref="FinishAt"/>).
/// </summary>
public sealed class ElementEngine
{
    public readonly object Gate = new();
    public readonly Readings R = new();
    private Aura[] _trig = [];
    private AuraState[] _st = [];
    private long[] _forceUntil = [], _activeSince = [], _finishFrom = [];
    private bool[] _off = [], _was = [];
    private readonly HashSet<string> _offIds = [];
    public ElementDoc? Doc { get; private set; }
    /// <summary>Counts every change of the readings or the document: a drawer redraws a still element only when this moved.</summary>
    public int Version { get; private set; }
    public void Touch() => Version++;
    /// <summary>No live readings (hub gone or page silent): nothing is shown except a test fire.</summary>
    public bool Hidden { get; set; }
    /// <summary>The owner's two overlay switches: an element it refuses is not evaluated (no drawing, no chime).</summary>
    public Func<Element, bool>? Shown { get; set; }

    /// <summary>Forgets the trigger state of the chosen elements, so an alert raised on old readings does not stay up.</summary>
    public void Forget(Func<Element, bool> which)
    {
        if (Doc is null) return;
        for (int i = 0; i < Doc.Elements.Length; i++) if (which(Doc.Elements[i])) { _st[i] = default; _was[i] = false; _finishFrom[i] = 0; }
        Version++;
    }

    /// <summary>An alert with "sound" on appeared, or its repeat time passed: at most one chime per evaluation.</summary>
    public event Action? Chime;
    private long[] _chimed = [];

    /// <summary>The trigger-only view of an element (kind and when from the alert trigger; a panel is a readout that is always true).</summary>
    public static Aura TriggerView(Element e)
    {
        if (!e.IsAlert) return new Aura(e.Id, e.Name, e.On, AuraKind.Readout, new Trigger(When.Always, -1, 0, 30, 2, 0, ""), [], 0, [], new LayoutSpec(0, 0, 0, double.NaN, double.NaN, 1, "row", 1, 1), Empty, 0, false);
        var t = e.Trigger!;
        var kind = t.Source switch { "hp" => AuraKind.Hp, "mp" => AuraKind.Mp, "exp" => AuraKind.Exp, _ => AuraKind.Buff };
        var when = t.When switch
        {
            "ends" => When.Ends, "active" => When.Active, "missing-for" => When.MissingFor, "below" => When.Below, "above" => When.Above, "changes" => When.Changes,
            "level-up" => When.LevelUp, "perHour-below" => When.PerHourBelow, "ttl-below" => When.TtlBelow, "left-below" => When.LeftBelow, _ => When.Always,
        };
        var conds = e.Only.Select(o => new Condition(o.Source, o.Op, o.Num, "", o.StrNorm, o.BuffId, o.Session, o.Field)).ToArray();
        return new Aura(e.Id, e.Name, e.On, kind, new Trigger(when, t.BuffId, t.Secs, t.Pct, t.Hyst, t.Value, ""), conds, e.HoldMs, [], new LayoutSpec(0, 0, 0, double.NaN, double.NaN, 1, "row", 1, 1), Empty, e.RepeatMs, e.RepeatSound);
    }
    private static readonly Effects Empty = new("system", 700, false, 4, "#ffffff", 1, "none", "#000000", 0, "none", 1);

    /// <summary>A new document. State of elements that keep their id is carried over (a rev bump while an alert is up does not reset it).</summary>
    public void SetDoc(ElementDoc? doc)
    {
        var old = Doc; var os = _st; var of = _forceUntil; var oa = _activeSince; var ow = _was; var ofi = _finishFrom;
        Doc = doc; int n = doc?.Elements.Length ?? 0;
        _trig = doc is null ? [] : [.. doc.Elements.Select(TriggerView)];
        _st = new AuraState[n]; _forceUntil = new long[n]; _activeSince = new long[n]; _finishFrom = new long[n]; _off = new bool[n]; _was = new bool[n];
        for (int i = 0; i < n; i++)
        {
            var id = doc!.Elements[i].Id; _off[i] = _offIds.Contains(id);
            if (old is null) continue;
            for (int k = 0; k < old.Elements.Length; k++) if (old.Elements[k].Id == id) { _st[i] = os[k]; _forceUntil[i] = of[k]; _activeSince[i] = oa[k]; _was[i] = ow[k]; _finishFrom[i] = ofi[k]; break; }
        }
        Version++;
    }

    public void SeedOff(IEnumerable<string> ids) { foreach (var id in ids) _offIds.Add(id); }
    /// <summary>The ids the owner switched off in MWatch (a local override on top of the document's own "on").</summary>
    public void SetOff(string id, bool off)
    {
        if (off) _offIds.Add(id); else _offIds.Remove(id);
        if (Doc is null) return;
        for (int i = 0; i < Doc.Elements.Length; i++) if (Doc.Elements[i].Id == id) { _off[i] = off; if (off) { _st[i] = default; _was[i] = false; } }
        Version++;
    }
    public bool IsOff(int i) => i < _off.Length && _off[i];

    /// <summary>Test-fire: the element shows for <paramref name="ms"/> whatever its trigger says.</summary>
    public void Force(string id, long now, int ms)
    {
        if (Doc is null) return;
        for (int i = 0; i < Doc.Elements.Length; i++) if (Doc.Elements[i].Id == id) _forceUntil[i] = now + ms;
        Version++;
    }

    /// <summary>
    /// Evaluates every element. Writes the indexes of the ones to draw (list order) to <paramref name="show"/> and returns how many. An element that just
    /// became inactive stays in the list until its finish animation is done.
    /// </summary>
    /// <summary>One bit per buff id element i has seen up (for one alert per ended buff).</summary>
    public long SeenBuffs(int i) => _st[i].SeenBuffs;

    public int Evaluate(long now, int[] show)
    {
        var d = Doc; if (d is null) return 0;
        if (_chimed.Length != d.Elements.Length) _chimed = new long[d.Elements.Length];
        bool chime = false;
        int n = 0;
        for (int i = 0; i < d.Elements.Length && n < show.Length; i++)
        {
            var e = d.Elements[i]; bool on = false;
            if (!_off[i] && e.On && (Shown?.Invoke(e) ?? true))
            {
                if (!Hidden || e.IsStatic) on = e.IsAlert ? Triggers.Evaluate(_trig[i], R, now, ref _st[i]) : true;
                if (!on && now < _forceUntil[i]) on = true;
            }
            if (on && !_was[i]) { _activeSince[i] = now; _finishFrom[i] = 0; }
            if (!on && _was[i]) _finishFrom[i] = now;
            if (on && e.IsAlert && e.RepeatSound && e.Trigger?.Source != "buff" && (!_was[i] || (e.RepeatMs > 0 && now - _chimed[i] >= e.RepeatMs))) { _chimed[i] = now; chime = true; }
            _was[i] = on;
            bool leaving = !on && !Hidden && !e.IsStatic && _finishFrom[i] != 0 && e.Fx.Anim.FinishKind != "none" && now - _finishFrom[i] < e.Fx.Anim.FinishMs;
            if (on || leaving) show[n++] = i;
        }
        if (chime) Chime?.Invoke();
        return n;
    }

    /// <summary>Milliseconds since the element appeared.</summary>
    public double ElapsedMs(int i, long now) => i < _activeSince.Length ? now - _activeSince[i] : 0;
    /// <summary>Milliseconds on the animation clock when it started to leave, or null while it stays.</summary>
    public double? FinishAt(int i) => i < _finishFrom.Length && _finishFrom[i] != 0 && !_was[i] ? _finishFrom[i] - _activeSince[i] : null;
}
