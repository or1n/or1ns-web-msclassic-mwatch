namespace MWatch.Aura;

public readonly record struct AnimState(double Dx, double Dy, double Scale, double Alpha, bool Done);

/// <summary>
/// Element animation as a pure function of time (port of formulas/overlay-anim.mjs; vectors overlay-anim-vectors.json). t = ms since the element appeared,
/// finishAt = ms when it started to leave (null while it stays), iconH = icon height in px. Main loops from t = 0: p = t / 1000 * speed; start u = t / ms; finish u = (t - finishAt) / ms.
/// </summary>
public static class ElementAnim
{
    private const double Tau = Math.PI * 2;
    private static double Clamp01(double n) => Math.Min(1, Math.Max(0, n));
    private static double R4(double n) => Math.Floor(n * 10000 + 0.5) / 10000 + 0;

    public static AnimState At(AnimSpec a, double t, double? finishAt, double iconH)
    {
        double I = a.Intensity / 100, p = Math.Max(0, t) / 1000 * a.Speed, H = iconH, dx = 0, dy = 0, scale = 1, alpha = 1; bool done = false;
        switch (a.MainKind)
        {
            case "bob": dy = -I * H * (1 - Math.Cos(Tau * p)) / 2; break;
            case "pulse": scale = 1 + 0.2 * I * Math.Sin(Tau * p); break;
            case "blink": alpha = p - Math.Floor(p) < 0.5 ? 1 : 1 - I; break;
            case "shake": dx = 0.1 * I * H * Math.Sin(4 * Tau * p); break;
            case "slide": dx = 0.5 * I * H * Math.Sin(Tau * p); break;
        }
        if (a.StartMs > 0 && t < a.StartMs)
        {
            double u = Clamp01(t / a.StartMs);
            if (a.StartKind == "fade") alpha *= u; else if (a.StartKind == "slide") dx += -(1 - u) * H; else if (a.StartKind == "pop") scale *= 0.5 + 0.5 * u;
        }
        if (finishAt is { } fa && t >= fa)
        {
            double u = a.FinishMs > 0 ? Clamp01((t - fa) / a.FinishMs) : 1;
            if (a.FinishKind == "fade") alpha *= 1 - u; else if (a.FinishKind == "slide") dx += u * H; else if (a.FinishKind == "shrink") scale *= 1 - u;
            done = u >= 1 || a.FinishKind == "none";
        }
        return new AnimState(R4(dx), R4(dy), R4(scale), R4(alpha), done);
    }
}
