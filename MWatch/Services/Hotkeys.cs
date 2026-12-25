using System.Text.Json;
namespace MWatch.Services;

/// <summary>
/// The shortcuts (M13): one config from the hub (GET api/hotkeys and SSE event hotkeys), keys as text like "Ctrl+Shift+R".
/// A key that is missing or does not parse falls back to its default, so MWatch never ends up without a working shortcut.
/// </summary>
public sealed class Hotkeys
{
    public const string DefReset = "Ctrl+Shift+R", DefPause = "Ctrl+Shift+P", DefPanic = "Ctrl+Shift+Pause";
    public string Reset { get; private set; } = DefReset;
    public string Pause { get; private set; } = DefPause;
    public string Panic { get; private set; } = DefPanic;
    public event Action? Changed;

    /// <summary>Read the hub's JSON ({ keys: { reset, pause, panic } } or the keys directly); bad input keeps the defaults.</summary>
    public void SetConfig(string json)
    {
        string r = DefReset, p = DefPause, k = DefPanic;
        try
        {
            using var d = JsonDocument.Parse(json);
            var root = d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty("keys", out var ks) ? ks : d.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                r = Pick(root, "reset", DefReset); p = Pick(root, "pause", DefPause); k = Pick(root, "panic", DefPanic);
            }
        }
        catch (JsonException) { /* defaults */ }
        if (r == Reset && p == Pause && k == Panic) return;
        Reset = r; Pause = p; Panic = k; Changed?.Invoke();
    }
    private static string Pick(JsonElement o, string name, string def) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && Combo.TryParse(v.GetString(), out _) ? Combo.Normalise(v.GetString()!) : def;

    /// <summary>One parsed combo: which modifiers and which virtual key.</summary>
    public readonly record struct Combo(bool Ctrl, bool Shift, bool Alt, int Vk)
    {
        public static bool TryParse(string? text, out Combo c)
        {
            c = default; if (string.IsNullOrWhiteSpace(text)) return false;
            bool ctrl = false, shift = false, alt = false; int vk = 0;
            foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                switch (raw.ToLowerInvariant())
                {
                    case "ctrl" or "control": ctrl = true; continue;
                    case "shift": shift = true; continue;
                    case "alt": alt = true; continue;
                }
                if (vk != 0) return false;
                vk = KeyVk(raw); if (vk == 0) return false;
            }
            if (vk == 0) return false;
            c = new Combo(ctrl, shift, alt, vk); return true;
        }
        public static string Normalise(string text) => TryParse(text, out var c) ? c.ToString() : text;
        public override string ToString() => string.Join("+", new[] { Ctrl ? "Ctrl" : null, Shift ? "Shift" : null, Alt ? "Alt" : null, KeyName(Vk) }.Where(x => x is not null));

        /// <summary>True while exactly these modifiers and the key are held (an extra Ctrl, Shift or Alt does not count).</summary>
        public bool IsDown() => IsDown(static vk => (Win32.GetAsyncKeyState(vk) & 0x8000) != 0);

        /// <summary>With Ctrl held, Windows reports the Pause key as VK_CANCEL (0x03) instead of VK_PAUSE (0x13).</summary>
        public bool IsDown(Func<int, bool> down) =>
            (down(Vk) || (Ctrl && Vk == 0x13 && down(0x03))) && down(0x11) == Ctrl && down(0x10) == Shift && down(0x12) == Alt;
        private static int KeyVk(string k)
        {
            if (k.Length == 1) { char c = char.ToUpperInvariant(k[0]); if (c is >= 'A' and <= 'Z' or >= '0' and <= '9') return c; }
            if (k.Length >= 2 && (k[0] == 'F' || k[0] == 'f') && int.TryParse(k[1..], out var f) && f is >= 1 and <= 24) return 0x6F + f;
            return k.ToLowerInvariant() switch
            {
                "space" => 0x20, "enter" => 0x0D, "tab" => 0x09, "pause" => 0x13, "insert" => 0x2D, "delete" => 0x2E, "home" => 0x24, "end" => 0x23,
                "pageup" => 0x21, "pagedown" => 0x22, "arrowleft" => 0x25, "arrowup" => 0x26, "arrowright" => 0x27, "arrowdown" => 0x28,
                "scrolllock" => 0x91, "backspace" => 0x08, _ => 0,
            };
        }
        private static string KeyName(int vk) => vk switch
        {
            >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)vk).ToString(),
            >= 0x70 and <= 0x87 => "F" + (vk - 0x6F),
            0x20 => "Space", 0x0D => "Enter", 0x09 => "Tab", 0x13 => "Pause", 0x2D => "Insert", 0x2E => "Delete", 0x24 => "Home", 0x23 => "End",
            0x21 => "PageUp", 0x22 => "PageDown", 0x25 => "ArrowLeft", 0x26 => "ArrowUp", 0x27 => "ArrowRight", 0x28 => "ArrowDown", 0x91 => "ScrollLock", 0x08 => "Backspace",
            _ => "",
        };
    }

    /// <summary>The combo for a stored text, or the default's combo when it does not parse.</summary>
    public static Combo Of(string text, string def) => Combo.TryParse(text, out var c) ? c : Combo.TryParse(def, out var d) ? d : default;
}
