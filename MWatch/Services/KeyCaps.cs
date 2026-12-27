using System.Collections.Concurrent;
using System.Drawing;

namespace MWatch.Services;

/// <summary>
/// The game's own key pictures for {key} (made by hub/tools/keycaps/make-keycaps.mjs, served at /data/sprites/keycaps/). The 1x picture is the
/// game's real pixels; AlertRender draws it at size / picture height through SharpScale, so every game pixel stays even.
/// A picture is fetched once in the background; until it is there (or when a key has none) AlertRender draws the old key.
/// </summary>
public static class KeyCaps
{
    private static readonly ConcurrentDictionary<string, Bitmap?> Cache = new();
    private static readonly ConcurrentDictionary<string, DateTime> Asked = new();
    private static readonly Dictionary<string, string> Names = new()
    {
        ["Control"] = "Ctrl", ["Shift"] = "Shift", ["Alt"] = "Alt", [" "] = "Space", ["Space"] = "Space", ["Escape"] = "Esc", ["Insert"] = "Ins", ["Delete"] = "Del",
        ["Home"] = "Hm", ["End"] = "End", ["PageUp"] = "Pup", ["PageDown"] = "Pdn", ["ScrollLock"] = "Slk", ["ArrowUp"] = "Up", ["ArrowDown"] = "Down", ["ArrowLeft"] = "Left",
        ["ArrowRight"] = "Right", ["-"] = "Minus", ["="] = "Equals", ["["] = "LBracket", ["]"] = "RBracket", ["\\"] = "Backslash", [";"] = "Semicolon", ["'"] = "Quote",
        ["`"] = "Backtick", [","] = "Comma", ["."] = "Period",
    };

    /// <summary>The file name of a key's picture: letters and digits upper case, F1..F12 as they are, the rest by name.</summary>
    public static string NameOf(string key)
    {
        if (Names.TryGetValue(key, out var n)) return n;
        if (key.Length == 1 && char.IsLetterOrDigit(key[0])) return key.ToUpperInvariant();
        return key.Length is 2 or 3 && (key[0] is 'f' or 'F') && key[1..].All(char.IsDigit) ? key.ToUpperInvariant() : key;
    }

    /// <summary>Blue keys in the game's keyboard window: Esc, F1..F12, Scroll Lock and the arrows. Every other key is red.</summary>
    public static bool IsBlue(string name) => name is "Esc" or "Slk" or "Up" or "Down" or "Left" or "Right" || (name.Length is 2 or 3 && name[0] == 'F' && name[1..].All(char.IsDigit));

    /// <summary>The picture is an opaque tile; the grey plate round the key is cut away so it follows the key's own shape.</summary>
    private static Bitmap Shaped(Bitmap src)
    {
        var rect = new Rectangle(0, 0, src.Width, src.Height); var o = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var from = src.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var px = new byte[src.Width * src.Height * 4]; System.Runtime.InteropServices.Marshal.Copy(from.Scan0, px, 0, px.Length); src.UnlockBits(from);
        var cut = PixelShape.Shape(px, src.Width, src.Height, [0x585E6D, 0x262A34]);
        var to = o.LockBits(rect, System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        System.Runtime.InteropServices.Marshal.Copy(cut, 0, to.Scan0, cut.Length); o.UnlockBits(to); src.Dispose(); return o;
    }

    /// <summary>The key's 1x picture when it is loaded; null while it is being fetched or when the hub has none (the caller draws the old key).</summary>
    public static Bitmap? Get(string key)
    {
        string name = NameOf(key), id = (IsBlue(name) ? "blue/" : "red/") + name;
        if (Cache.TryGetValue(id, out var bmp)) return bmp;
        if (!Asked.TryGetValue(id, out var at) || DateTime.UtcNow - at > TimeSpan.FromSeconds(15))
        {
            Asked[id] = DateTime.UtcNow;
            _ = Task.Run(async () =>
            {
                try
                {
                    using var http = new HttpClient { BaseAddress = HubClient.Base, Timeout = TimeSpan.FromSeconds(3) };
                    var bytes = await http.GetByteArrayAsync($"data/sprites/keycaps/x1/{id}.png");
                    using var ms = new MemoryStream(bytes); using var tmp = new Bitmap(ms);
                    Cache[id] = Shaped(new Bitmap(tmp));
                }
                catch { /* hub off or no such key: asked again after 15 s */ }
            });
        }
        return null;
    }
}
