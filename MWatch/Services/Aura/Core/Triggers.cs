using System.Text;

namespace MWatch.Aura;

/// <summary>The newest readings the triggers look at. NaN (or None / a null map) means "no reading yet": a trigger then keeps its state.</summary>
public sealed class Readings
{
    public const int MaxBuffs = 64;
    /// <summary>The buff list is known (the page is sharing): an empty list is a real answer ("none is up").</summary>
    public bool HasBuffs;
    public int BuffCount;
    public readonly int[] BuffId = new int[MaxBuffs];
    public readonly bool[] BuffOn = new bool[MaxBuffs];
    /// <summary>Seconds left when known, else NaN.</summary>
    public readonly double[] BuffRem = new double[MaxBuffs];
    public double HpPct = double.NaN, MpPct = double.NaN, ExpPct = double.NaN, ExpPerHour = double.NaN, ExpLevel = double.NaN, ExpTtlSecs = double.NaN, ExpLeft = double.NaN;
    public SessionState Session;
    public string? Map { get; private set; }
    public string MapNorm { get; private set; } = "";

    public Readings() { Array.Fill(BuffRem, double.NaN); }

    /// <summary>Sets the map name; the normalised form is made only when it changes (not in the hot path).</summary>
    public void SetMap(string? map)
    {
        if (string.Equals(map, Map, StringComparison.Ordinal)) return;
        Map = map; MapNorm = Triggers.NormMap(map);
    }
}

/// <summary>Per-aura state carried between evaluations (hysteresis, "seen", level, hold). A struct: no allocation.</summary>
public struct AuraState
{
    public bool Active, HasSince, HasLastTrue, Seen, HasMissing, HasLast, HasLevel, HasMap;
    public long SeenBuffs;   // one bit per buff id seen up, for "any buff ends"
    public long Since, LastTrue, MissingSince;
    public double Last, Level;
    public string? Map;
}

/// <summary>
/// Trigger evaluation (port of formulas/overlay-triggers.mjs; both read formulas/overlay-trigger-vectors.json). Pure and allocation-free:
/// the hot path touches only arrays, structs and strings that already exist.
/// </summary>
public static class Triggers
{
    private enum Tri { False, True, Null }

    /// <summary>Lower case, angle brackets as spaces, blanks collapsed: "Hidden Street Free Market &lt;16&gt;" equals "hidden street free market 16".</summary>
    public static string NormMap(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length); bool gap = false;
        foreach (var ch in s)
        {
            if (ch is '<' or '>' || char.IsWhiteSpace(ch)) { gap = sb.Length > 0; continue; }
            if (gap) { sb.Append(' '); gap = false; }
            sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

    private static bool Cmp(double a, string op, double b) => op switch { "<" => a < b, "<=" => a <= b, ">" => a > b, ">=" => a >= b, "==" => a == b, _ => false };
    private static Tri T(bool b) => b ? Tri.True : Tri.False;

    private static bool BuffsOn(Readings r, int id, out double minRem)
    {
        bool on = false; minRem = double.PositiveInfinity;
        for (int i = 0; i < r.BuffCount; i++)
            if ((id < 0 || r.BuffId[i] == id) && r.BuffOn[i]) { on = true; if (!double.IsNaN(r.BuffRem[i]) && r.BuffRem[i] < minRem) minRem = r.BuffRem[i]; }
        return on;
    }

    private static Tri Check(Condition c, Readings r)
    {
        switch (c.Source)
        {
            case "hp": case "mp": case "exp":
                double v = c.Source == "hp" ? r.HpPct : c.Source == "mp" ? r.MpPct : c.Field switch { "perHour" => r.ExpPerHour, "ttlSecs" => r.ExpTtlSecs, "left" => r.ExpLeft, _ => r.ExpPct };
                return double.IsNaN(v) || double.IsNaN(c.Num) ? Tri.Null : T(Cmp(v, c.Op, c.Num));
            case "buff":
                if (!r.HasBuffs) return Tri.Null;
                bool on = BuffsOn(r, c.BuffId, out _);
                return T(c.Op == "missing" ? !on : on);
            case "map":
                if (string.IsNullOrEmpty(r.Map)) return Tri.Null;
                return T(c.Op == "contains" ? r.MapNorm.Contains(c.StrNorm, StringComparison.Ordinal) : r.MapNorm == c.StrNorm);
            case "session":
                return r.Session == SessionState.None ? Tri.Null : T(r.Session == c.Session);
            default: return Tri.Null;
        }
    }

    /// <summary>The trigger without conditions and hold. Extras (seen, last, level ...) are written to <paramref name="nx"/>.</summary>
    private static Tri Raw(Aura a, Readings r, long now, in AuraState st, ref AuraState nx)
    {
        var t = a.Trigger;
        switch (a.Kind)
        {
            case AuraKind.Buff: case AuraKind.BuffRow:
            {
                if (!r.HasBuffs) return Tri.Null;
                bool on = BuffsOn(r, t.BuffId, out double rem);
                switch (t.When)
                {
                    case When.Active: return T(on);
                    case When.Always: return Tri.True;
                    case When.Ends:
                        if (t.BuffId < 0)
                        {   // any one of them ending counts, also while others are still up
                            long up = 0, down = 0;
                            for (int i = 0; i < r.BuffCount; i++) { if (r.BuffOn[i]) up |= 1L << (r.BuffId[i] & 63); else down |= 1L << (r.BuffId[i] & 63); }
                            nx.SeenBuffs = st.SeenBuffs | up;
                            return T((t.Secs > 0 && on && !double.IsPositiveInfinity(rem) && rem <= t.Secs) || (nx.SeenBuffs & down) != 0);
                        }
                        if (t.Secs > 0 && on && !double.IsPositiveInfinity(rem) && rem <= t.Secs) { nx.Seen = true; return Tri.True; }
                        nx.Seen = on || st.Seen;
                        return T(!on && st.Seen);
                    case When.MissingFor:
                        if (on) { nx.HasMissing = false; nx.Seen = true; return Tri.False; }
                        long since = st.HasMissing ? st.MissingSince : now;
                        nx.HasMissing = true; nx.MissingSince = since;
                        return T(now - since >= t.Secs * 1000);
                    default: return Tri.Null;
                }
            }
            case AuraKind.Hp: case AuraKind.Mp:
            {
                double p = a.Kind == AuraKind.Hp ? r.HpPct : r.MpPct;
                if (double.IsNaN(p)) return Tri.Null;
                switch (t.When)
                {
                    case When.Below: return T(st.Active ? p < t.Pct + t.Hyst : p < t.Pct);
                    case When.Above: return T(st.Active ? p > t.Pct - t.Hyst : p > t.Pct);
                    case When.Changes: nx.Last = p; nx.HasLast = true; return T(st.HasLast && st.Last != p);
                    default: return Tri.Null;
                }
            }
            case AuraKind.Exp:
                if (t.When == When.LevelUp)
                {
                    if (double.IsNaN(r.ExpLevel)) return Tri.Null;
                    nx.Level = r.ExpLevel; nx.HasLevel = true; return T(st.HasLevel && r.ExpLevel > st.Level);
                }
                if (t.When == When.PerHourBelow) return double.IsNaN(r.ExpPerHour) ? Tri.Null : T(r.ExpPerHour < t.Value);
                if (t.When == When.TtlBelow) return double.IsNaN(r.ExpTtlSecs) ? Tri.Null : T(r.ExpTtlSecs < t.Value);
                if (t.When == When.LeftBelow) return double.IsNaN(r.ExpLeft) ? Tri.Null : T(r.ExpLeft < t.Value);
                return Tri.Null;
            case AuraKind.Readout: return Tri.True;
            case AuraKind.Map:
                if (t.When == When.Always) return Tri.True;
                if (string.IsNullOrEmpty(r.Map)) return Tri.Null;
                switch (t.When)
                {
                    case When.Is: return T(r.MapNorm == t.NameNorm);
                    case When.Contains: return T(r.MapNorm.Contains(t.NameNorm, StringComparison.Ordinal));
                    case When.Changes: nx.Map = r.MapNorm; nx.HasMap = true; return T(st.HasMap && st.Map != r.MapNorm);
                    default: return Tri.Null;
                }
            case AuraKind.Session:
                if (t.When == When.Always) return Tri.True;
                if (r.Session == SessionState.None) return Tri.Null;
                return T((t.When == When.Running && r.Session == SessionState.Running) || (t.When == When.Paused && r.Session == SessionState.Paused));
            default: return Tri.Null;
        }
    }

    /// <summary>Evaluates one aura on the newest readings; returns whether it is active and updates the carried state.</summary>
    public static bool Evaluate(Aura a, Readings r, long now, ref AuraState st)
    {
        if (!a.On) { st = default; return false; }
        var nx = st;
        var v = Raw(a, r, now, in st, ref nx);
        if (v == Tri.True)
            foreach (var c in a.Conditions)
            {
                var ok = Check(c, r);
                if (ok == Tri.False) { v = Tri.False; break; }
                if (ok == Tri.Null) { v = Tri.Null; break; }
            }
        if (v == Tri.Null) return st.Active;   // no reading: keep the state as it was
        bool on = v == Tri.True;
        if (on) { nx.LastTrue = now; nx.HasLastTrue = true; }
        bool active = on || (a.HoldMs > 0 && nx.HasLastTrue && now - nx.LastTrue < a.HoldMs);
        if (active) { if (!(st.Active && st.HasSince)) { nx.Since = now; } nx.HasSince = true; } else nx.HasSince = false;
        nx.Active = active;
        st = nx;
        return active;
    }
}
