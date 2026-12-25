using System.Drawing;
using System.Globalization;
using MWatch.Services;

namespace MWatch.Aura;

/// <summary>The gauge block and the value texts the element renderer shares.</summary>
internal static class AuraRender
{
    /// <summary>The vitals bar in the configurable game look (see <see cref="GaugeDraw"/>). False until the pictures are loaded.</summary>
    internal static bool GameBar(Graphics g, RectangleF rf, string stat, double pct, VitalsReading? v, VitalsLook look, bool backdrop = true, string style = "game") => GaugeDraw.Block(g, rf, stat, pct, v, look, backdrop, style);

    /// <summary>The small value text of a gauge: [cur/max] for HP and MP, cur[pct%] for EXP.</summary>
    internal static string BlockText(string stat, double pct, VitalsReading? v)
    {
        string p2 = pct.ToString(stat == "exp" ? "0.00" : "0", CultureInfo.InvariantCulture);
        return stat == "exp" ? (v?.ExpCur is { } ec ? $"{ec:0}[{p2}%]" : $"[{p2}%]") : (stat == "hp" ? v?.Hp : v?.Mp) is { } vb ? $"[{vb.Cur:0}/{vb.Max:0}]" : $"[{p2}%]";
    }

    private static string Eta(double? ms) { if (ms is not { } m || m <= 0 || !double.IsFinite(m)) return "--"; var t = TimeSpan.FromMilliseconds(m); return t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m" : $"{t.Minutes}m {t.Seconds}s"; }
    public static string EtaText(double? ms) => Eta(ms);
}
