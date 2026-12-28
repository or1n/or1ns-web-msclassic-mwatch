using MWatch.Aura;

namespace MWatch.Services;

// Small rules without any Windows or network call, so MWatch.Tests can run them.

/// <summary>Which window is the game: the game program (its exe name and folder) AND the title text from the settings. A title alone never counts.</summary>
public static class GameMatch
{
    public const string ProcessName = "MapleStory";
    public static bool Title(string title, string part) => !string.IsNullOrWhiteSpace(part) && title.Contains(part, StringComparison.OrdinalIgnoreCase);
    /// <summary>The folder MapleStory Classic World is installed in; other MapleStory clients have their own.</summary>
    public const string ClassicFolder = "maplestorycw";
    public static bool Is(string title, string? process, string part, string? imagePath = null, string? wanted = null) => Rank(title, process, imagePath, part, wanted) > 0;

    /// <summary>
    /// 0: not the game. 2: the MapleStory Classic program, or exactly the one named in the settings.
    /// 1: a MapleStory process whose folder could not be read. <paramref name="wanted"/> (the setting) is an exe name or the end of a path.
    /// </summary>
    public static int Rank(string title, string? process, string? imagePath, string part, string? wanted)
    {
        if (!Title(title, part)) return 0;
        var path = imagePath?.Replace('/', (char)92) ?? "";
        var file = path.Length > 0 ? path[(path.LastIndexOf((char)92) + 1)..] : process is null ? "" : process + ".exe";
        var want = (wanted ?? "").Trim().Trim('"').Replace('/', (char)92);
        if (want.Length > 0)
        {
            if (want.Length > 2 && want[1] == ':') want = want[2..];   // a full path: Windows reports the drive under another name
            if (want.Contains((char)92)) return path.EndsWith((char)92 + want.TrimStart((char)92), StringComparison.OrdinalIgnoreCase) ? 2 : 0;
            if (!want.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) want += ".exe";
            return string.Equals(file, want, StringComparison.OrdinalIgnoreCase) ? 2 : 0;
        }
        if (!string.Equals(file, ProcessName + ".exe", StringComparison.OrdinalIgnoreCase)) return 0;
        if (path.Length == 0) return 1;
        return path.Contains((char)92 + ClassicFolder + (char)92, StringComparison.OrdinalIgnoreCase) ? 2 : 0;
    }
}

/// <summary>One window in the stacking order, as seen from the game upwards.</summary>
public readonly record struct ZWin(IntPtr Handle, bool Visible, bool Topmost);

/// <summary>Where an overlay must go so that it lies directly above the game: whatever covers the game then covers the overlay too.</summary>
public static class ZOrderRule
{
    public enum Move { None, TopOfBand, After }

    /// <summary>
    /// <paramref name="above"/>: the windows above the game, the nearest first. <paramref name="ours"/>: MWatch's other overlay windows,
    /// which may lie between. The overlay is in place when no other visible window separates it from the game and it is in the game's band
    /// (topmost or not).
    /// </summary>
    public static (Move Move, IntPtr After) Decide(IReadOnlyList<ZWin> above, IntPtr self, IReadOnlySet<IntPtr> ours, bool selfTopmost, bool gameTopmost)
    {
        foreach (var w in above)
        {
            if (w.Handle == self) { if (selfTopmost == gameTopmost) return (Move.None, IntPtr.Zero); break; }
            if (w.Visible && !ours.Contains(w.Handle)) break;
        }
        foreach (var w in above)
        {
            if (w.Handle == self) continue;
            return w.Topmost == gameTopmost ? (Move.After, w.Handle) : (Move.TopOfBand, IntPtr.Zero);
        }
        return (Move.TopOfBand, IntPtr.Zero);
    }
}

/// <summary>Whether the window in front is the Maple Watch page (it handles the session hotkeys itself then).</summary>
public static class MapleWatchPage
{
    private const string Name = "Maple Watch";
    public static bool InFront(string title)
    {
        if (!title.StartsWith(Name, StringComparison.Ordinal)) return false;
        var rest = title.AsSpan(Name.Length);
        // "Maple Watch", "Maple Watch - <browser>", "Maple Watch and 2 more pages - ..." (not "Maple Watch overlay" or "... alerts")
        return rest.Length == 0 || rest.StartsWith(" - ") || rest.StartsWith(" \u2014 ") || rest.StartsWith(" \u2013 ") || rest.StartsWith(" and ");
    }
}

/// <summary>The address a picture may be loaded from: the local hub only.</summary>
public static class IconUrl
{
    /// <summary>A data: address stays; a hub address stays; a web address goes through the hub's /api/icon (which only serves its own copies); anything else is refused.</summary>
    public static string? Resolve(string? src, string origin)
    {
        if (string.IsNullOrEmpty(src)) return null;
        if (src.StartsWith("data:", StringComparison.Ordinal)) return src;
        if (src.StartsWith('/')) return src.Length > 1 && (src[1] == '/' || src[1] == (char)92) ? null : origin + src;
        if (src.StartsWith(origin + "/", StringComparison.OrdinalIgnoreCase)) return src;
        if (src.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || src.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return origin + "/api/icon?src=" + Uri.EscapeDataString(src);
        return null;
    }
}

/// <summary>How long a pushed reading counts. The page posts every second, so five seconds without one means it stopped.</summary>
public static class Freshness
{
    public const long MaxAgeMs = 5000;
    /// <summary><paramref name="at"/> is the tick count of the last push, 0 when there is none.</summary>
    public static bool Alive(long at, long now) => at != 0 && now - at <= MaxAgeMs;
}

/// <summary>Remembers failed downloads for a short time: no request on every frame, and no failure kept for the whole run.</summary>
public sealed class RetryGate(long waitMs)
{
    private readonly Dictionary<string, long> _failed = new(StringComparer.Ordinal);
    public void Failed(string key, long now) { lock (_failed) _failed[key] = now; }
    public void Succeeded(string key) { lock (_failed) _failed.Remove(key); }
    public bool Waiting(string key, long now) { lock (_failed) return _failed.TryGetValue(key, out var at) && now - at < waitMs; }
    public void Clear() { lock (_failed) _failed.Clear(); }
}

/// <summary>Files are written whole: a temporary file first, then swapped in.</summary>
public static class SafeFile
{
    public static void Write(string path, byte[] bytes)
    {
        var temp = path + "." + Environment.CurrentManagedThreadId + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
    }
    public static void Write(string path, string text) => Write(path, System.Text.Encoding.UTF8.GetBytes(text));
    /// <summary>Keeps a file that cannot be read as name.bad, so the next save does not destroy it.</summary>
    public static void SetAside(string path) { if (File.Exists(path)) File.Move(path, path + ".bad", overwrite: true); }
}

/// <summary>Where the hub's write token file may be. The token itself is never copied: MWatch only learns the folder.</summary>
public static class TokenPaths
{
    /// <summary>The file publish.ps1 writes beside the program: one line, the hub's data folder.</summary>
    public const string DataRootFile = "data-root.txt";
    public static IEnumerable<string> Candidates(string? envRoot, string baseDir)
    {
        if (envRoot is { Length: > 0 }) { yield return Path.Combine(envRoot, "write-token"); yield break; }
        var note = Path.Combine(baseDir, DataRootFile);
        if (File.Exists(note) && File.ReadAllText(note).Trim() is { Length: > 0 } root) yield return Path.Combine(root, "write-token");
        // run from the source tree: the "userdata" folder next to the web-apps folder, found by walking up from the program
        for (var d = new DirectoryInfo(baseDir); d is not null; d = d.Parent) yield return Path.Combine(d.FullName, "userdata", "write-token");
    }
}

/// <summary>Where the hub is: MSC_HUB_ORIGIN, else this PC on the port the user chose (ports.json, written by the tray), else 8770.</summary>
public static class HubAddress
{
    public const int DefaultPort = 8770;
    /// <summary>SUITE_PORTS_FILE alone when set, else ports.json in every folder the write token is looked for in.</summary>
    public static IEnumerable<string> PortFiles(string? envFile, string? envRoot, string baseDir)
    {
        if (envFile is { Length: > 0 }) return [envFile];
        return TokenPaths.Candidates(envRoot, baseDir).Select(t => Path.Combine(Path.GetDirectoryName(t)!, "ports.json"));
    }

    /// <summary>The "msclassic" entry when it is a whole number 1024 to 65535; a missing or broken file means the default.</summary>
    public static int Port(IEnumerable<string> files)
    {
        try
        {
            if (files.FirstOrDefault(File.Exists) is not { } file) return DefaultPort;
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));   // ReadAllText drops a BOM
            if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && doc.RootElement.TryGetProperty("msclassic", out var v)
                && v.ValueKind == System.Text.Json.JsonValueKind.Number && v.TryGetDouble(out var d) && d is >= 1024 and <= 65535 && d == Math.Floor(d)) return (int)d;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException) { }
        return DefaultPort;
    }

    public static Uri Resolve(string? envOrigin, string? envFile, string? envRoot, string baseDir) =>
        new((envOrigin is { Length: > 0 } ? envOrigin : "http://127.0.0.1:" + Port(PortFiles(envFile, envRoot, baseDir))).TrimEnd('/') + "/");
}

/// <summary>Which of the two overlay switches rules an element.</summary>
public static class ElementSwitches
{
    /// <summary>Vitals panels follow "HP, MP and EXP over the game"; alerts and a buffs-only row follow "alerts over the game".</summary>
    public static bool Shown(Element e, bool alerts, bool vitals) => e.IsPanel && e.Show is { AnyBesidesBuffs: true } ? vitals : alerts;
}
