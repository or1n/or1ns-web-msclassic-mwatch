using System.Text.Json;
using System.Text.Json.Serialization;

namespace MWatch.Services;

// What the Maple Watch page reports (POST /api/mwatch/state), as the hub relays it.
public sealed record BuffInfo(int I, string Name, bool Learned, int Duration, string? Cls, string? Status, string? Hotkey = null, string? Icon = null, bool Item = false, double? Left = null, double? Slot = null);
public sealed record RecInfo(int I, string? Name, bool Armed, int Secs, int Frames, string? Session);
public sealed record ReviewInfo(string? Name, int Frames, int Kept, string? Session);
public sealed record RecConfig(string? Key, int Secs, int Every, bool AutoStop);
public sealed record ArmInfo(string? Key, bool Armed);
public sealed record PageState(string? Preset, bool Sharing, string? Count, List<BuffInfo>? Buffs, RecInfo? Rec, ReviewInfo? Review, RecConfig? Cfg, long At, long Seq, ArmInfo? Arm);
public sealed record OverlayAlert(long Id, string? Text, long At, string? Buff = null, string? Icon = null, string? Key = null, bool Hold = false, bool Clear = false);

/// <summary>The alert design from Maple Watch's Alert design tab (data/overlay.json). Same fields as hub/web/overlay-render.mjs.</summary>
public sealed record OverlayDesign
{
    public int V { get; init; } = 2;
    public string Text { get; init; } = "Recast {buff} · press {key}";
    public string Font { get; init; } = "Segoe UI";
    public int Weight { get; init; } = 700;
    public bool Italic { get; init; }
    public float Size { get; init; } = 3f;          // % of the game window's width
    public string Color { get; init; } = "#ffd23f";
    public float Opacity { get; init; } = 100f;      // %
    public float X { get; init; } = 50f;             // % across
    public float Y { get; init; } = 22f;             // % down
    public string Effect { get; init; } = "outline"; // none outline double glow neon shadow 3d
    public string EffectColor { get; init; } = "#000000";
    public float EffectW { get; init; } = 3f;        // px at 1080p
    public string Anim { get; init; } = "pulse";
    public float Speed { get; init; } = 0.8f;        // seconds per cycle
    public float Show { get; init; } = 6f;
    public string Layout { get; init; } = "row";
    public float TextDx { get; init; }
    public float TextDy { get; init; }     // row, or stack: the buff picture on top, the rest under it           // seconds on screen
    public Dictionary<string, TokenStyle>? Tokens { get; init; }
    public ArrLayout? Arr { get; init; }   // linked icon+key layout (M6); null or Arr.On false = the old layout
    // version 1 fields, read once and turned into the v2 ones
    public string? Stroke { get; init; }
    public float? StrokeW { get; init; }

    public OverlayDesign Upgraded() => V >= 2 ? this : this with
    {
        V = 2,
        EffectColor = Stroke ?? EffectColor,
        EffectW = StrokeW ?? EffectW,
        Effect = (StrokeW ?? 3) > 0 ? "outline" : "none",
    };
    public TokenStyle Token(string part) => Tokens is not null && Tokens.TryGetValue(part, out var t) ? t
        : part == "buff" ? new TokenStyle("#ffffff", 900, 1.1f, false) : part == "icon" ? new TokenStyle("#ffffff", 400, 1.4f, false) : new TokenStyle("#7fdbff", 700, 1f, false);
}
/// <summary>Mode: "text" (the name or key as letters) or "icon" (the buff's picture, or the key as a keyboard key).</summary>
public sealed record TokenStyle(string Color, int Weight, float Scale, bool Italic, string? Mode = null, float Dx = 0, float Dy = 0);
public sealed record KeyRequest(long Id, string? Key, string? Rule, long At);
public sealed record OverlayDoc(OverlayDesign? Design);   // the hub's overlay config: one design for buff, HP and MP alerts (parts and parseFps are read by the page)
public sealed record LivePreview(bool On, OverlayDesign? Design, string? Buff, string? Key, string? Icon = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, NumberHandling = JsonNumberHandling.AllowReadingFromString)]
[JsonSerializable(typeof(PageState))]
[JsonSerializable(typeof(ArmInfo))]
[JsonSerializable(typeof(KeyRequest))]
[JsonSerializable(typeof(OverlayAlert))]
[JsonSerializable(typeof(OverlayDoc))]
[JsonSerializable(typeof(OverlayDesign))]
[JsonSerializable(typeof(LivePreview))]
[JsonSerializable(typeof(Dictionary<string, JsonElement>))]
internal sealed partial class Json : JsonSerializerContext;
