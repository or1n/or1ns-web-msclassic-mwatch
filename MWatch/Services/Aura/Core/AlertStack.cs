namespace MWatch.Aura;

/// <summary>An alert box set to "any buff" shows one alert per buff that ended, stacked from the box's own place. Pure.</summary>
public static class AlertStack
{
    /// <summary>Whether this buff gets its own alert: seen up and now gone, or (with a warning time) about to end. A buff switched off never does.</summary>
    public static bool IsLost(long seen, int id, bool on, string? status, double secs, double left) =>
        on ? secs > 0 && left <= secs : (seen & 1L << (id & 63)) != 0 && status != "off";

    /// <summary>How far the k-th alert sits from the first one: downwards, or upwards when the box is low on the screen.</summary>
    public static double OffsetY(double boxY, double boxH, int k, double areaH) => k * (boxH + areaH / 270) * (boxY + boxH / 2 > areaH * 0.6 ? -1 : 1);
}
