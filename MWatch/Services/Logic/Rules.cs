using MWatch.Aura;

namespace MWatch.Services;

// Small rules without any Windows or network call, so MWatch.Tests can run them.

/// <summary>Which window is the game: the real game process AND the title text from the settings.</summary>
public static class GameMatch
{
    public const string ProcessName = "MapleStory";
    public static bool Title(string title, string part) => !string.IsNullOrWhiteSpace(part) && title.Contains(part, StringComparison.OrdinalIgnoreCase);
    public static bool Is(string title, string? process, string part) => Title(title, part) && string.Equals(process, ProcessName, StringComparison.OrdinalIgnoreCase);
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

/// <summary>Which of the two overlay switches rules an element.</summary>
public static class ElementSwitches
{
    /// <summary>Vitals panels follow "HP, MP and EXP over the game"; alerts and a buffs-only row follow "alerts over the game".</summary>
    public static bool Shown(Element e, bool alerts, bool vitals) => e.IsPanel && e.Show is { AnyBesidesBuffs: true } ? vitals : alerts;
}
