namespace MWatch.Aura;

/// <summary>The watch-area names every surface uses (mirror of hub formulas/watch-area-names.json; MWatch.Tests compares the two).</summary>
public static class WatchAreaNames
{
    public static readonly (string Id, string Name)[] All =
    [
        ("buff", "Buff watch area"), ("vitals", "Vitals watch area"), ("hp", "HP watch area"), ("mp", "MP watch area"), ("exp", "EXP watch area"), ("map", "Map watch area"),
    ];
    public static string Of(string id) { foreach (var (i, n) in All) if (i == id) return n; return id; }
}
