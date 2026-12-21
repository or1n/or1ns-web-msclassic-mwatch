namespace MWatch.Services;

/// <summary>The linked alert layout (roadmap M6): icon and key are one unit, key sized as a ratio of the icon. Same fields as "arr" in overlay.json.</summary>
public sealed record ArrLayout
{
    public bool On { get; init; }
    public bool Icon { get; init; } = true;
    public bool Key { get; init; } = true;
    public string Place { get; init; } = "left";        // unit vs text: left right top bottom overlay
    public string KeyPlace { get; init; } = "overlap";  // key vs icon: right left top bottom overlap
    public string Front { get; init; } = "key";         // drawn last (on top): text icon key
    public float IconScale { get; init; } = 1.6f;
    public float KeyRatio { get; init; } = 0.6f;
    public float Overlap { get; init; } = 0.4f;
    public float Gap { get; init; } = 8f;               // px at 1080p

    private static float C(float v, float lo, float hi, float def) => float.IsFinite(v) ? Math.Clamp(v, lo, hi) : def;
    private static string Pick(string? v, string[] ok, string def) => v is not null && Array.IndexOf(ok, v) >= 0 ? v : def;
    /// <summary>Same limits as upgrade() in overlay-render.mjs.</summary>
    public ArrLayout Clamped() => this with
    {
        Place = Pick(Place, ["left", "right", "top", "bottom", "overlay"], "left"),
        KeyPlace = Pick(KeyPlace, ["right", "left", "top", "bottom", "overlap"], "overlap"),
        Front = Pick(Front, ["text", "icon", "key"], "key"),
        IconScale = C(IconScale, 0.5f, 4f, 1.6f), KeyRatio = C(KeyRatio, 0.2f, 1.5f, 0.6f), Overlap = C(Overlap, 0f, 1f, 0.4f), Gap = C(Gap, -40f, 80f, 8f),
    };
}

/// <summary>Pure geometry of the linked layout, no drawing. Mirrors renderLinked() in hub/web/overlay-render.mjs.</summary>
public static class AlertLinkedLayout
{
    public readonly record struct Result(float Tw, float Th, float TextX, float TextY, float IconX, float IconY, float KeyX, float KeyY, float UnitW, float UnitH);

    /// <param name="hasIcon">draw the icon</param><param name="hasKey">draw the key</param>
    /// <param name="iconH">icon height (square, width = iconW)</param><param name="keyH">key box height (key px * 1.15)</param>
    /// <param name="gap">gap in pixels (already scaled)</param>
    /// <returns>Offsets from the top-left of the whole alert box; icon/key Y are top edges.</returns>
    public static Result Compute(ArrLayout a, bool hasIcon, bool hasKey, float iconW, float iconH, float keyW, float keyH, float textW, float textH, float gap)
    {
        float iw = hasIcon ? iconW : 0, ih = hasIcon ? iconH : 0, kw = hasKey ? keyW : 0, kh = hasKey ? keyH : 0;
        float mw = iw, mh = ih, ix = 0, iy = 0, kx = 0, ky = 0;
        if (hasIcon && hasKey)
        {
            float o = a.Overlap;
            switch (a.KeyPlace)
            {
                case "right": mw = iw + gap + kw; mh = Math.Max(ih, kh); iy = (mh - ih) / 2; kx = iw + gap; ky = (mh - kh) / 2; break;
                case "left": mw = iw + gap + kw; mh = Math.Max(ih, kh); ix = kw + gap; iy = (mh - ih) / 2; ky = (mh - kh) / 2; break;
                case "top": mw = Math.Max(iw, kw); mh = ih + gap + kh; ix = (mw - iw) / 2; iy = kh + gap; kx = (mw - kw) / 2; break;
                case "bottom": mw = Math.Max(iw, kw); mh = ih + gap + kh; ix = (mw - iw) / 2; kx = (mw - kw) / 2; ky = ih + gap; break;
                default: kx = iw - kw * o; ky = ih - kh * o; mw = Math.Max(iw, kx + kw); mh = Math.Max(ih, ky + kh); break;
            }
        }
        else if (hasKey) { mw = kw; mh = kh; }
        bool hasM = hasIcon || hasKey, hasT = textW > 0;
        float tw, th, mx = 0, my = 0, tx = 0, ty = 0;
        if (a.Place == "overlay" || !hasM || !hasT) { tw = Math.Max(mw, textW); th = Math.Max(mh, textH); mx = (tw - mw) / 2; my = (th - mh) / 2; tx = (tw - textW) / 2; ty = (th - textH) / 2; }
        else if (a.Place == "left") { tw = mw + gap + textW; th = Math.Max(mh, textH); my = (th - mh) / 2; tx = mw + gap; ty = (th - textH) / 2; }
        else if (a.Place == "right") { tw = mw + gap + textW; th = Math.Max(mh, textH); mx = textW + gap; my = (th - mh) / 2; ty = (th - textH) / 2; }
        else if (a.Place == "top") { tw = Math.Max(mw, textW); th = mh + gap + textH; mx = (tw - mw) / 2; tx = (tw - textW) / 2; ty = mh + gap; }
        else { tw = Math.Max(mw, textW); th = mh + gap + textH; mx = (tw - mw) / 2; tx = (tw - textW) / 2; my = textH + gap; }
        return new Result(tw, th, tx, ty, mx + ix, my + iy, mx + kx, my + ky, mw, mh);
    }
}
