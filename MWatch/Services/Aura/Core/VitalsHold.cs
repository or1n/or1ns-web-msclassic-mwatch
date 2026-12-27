using MWatch.Services;

namespace MWatch.Aura;

/// <summary>For drawing only: a value the reader could not read this time keeps its last one for <see cref="Ms"/>, so gauges do not flicker.</summary>
public sealed class VitalsHold
{
    public const long Ms = 10_000;
    private (VitalsBar V, long At)? _hp, _mp;
    private (double Cur, double Pct, long At)? _exp;

    public VitalsReading Fill(VitalsReading r, long now)
    {
        if (!r.Sharing || r.AgeMs is < 0 or >= 5000) { _hp = _mp = null; _exp = null; return r; }
        if (r.Hp is { } h) _hp = (h, now);
        if (r.Mp is { } m) _mp = (m, now);
        if (r.ExpCur is { } c && r.ExpPct is { } p) _exp = (c, p, now);
        var hp = r.Hp ?? (_hp is { } a && now - a.At <= Ms ? a.V : null);
        var mp = r.Mp ?? (_mp is { } b && now - b.At <= Ms ? b.V : null);
        var exp = _exp is { } x && now - x.At <= Ms ? x : (ValueTuple<double, double, long>?)null;
        return r with { Hp = hp, Mp = mp, ExpCur = r.ExpCur ?? exp?.Item1, ExpPct = r.ExpPct ?? exp?.Item2 };
    }
}
