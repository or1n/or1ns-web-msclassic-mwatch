namespace MWatch.Services;

/// <summary>Training-session commands to the hub: quick reset and the meso reading. Defensive: a missing route (404) or a stopped hub is logged, never thrown.</summary>
public sealed class SessionLink
{
    private readonly HubClient _hub;
    private double _lastMeso = -1;
    public event Action<string>? Logged;
    public SessionLink(HubClient hub) => _hub = hub;

    public async Task<bool> ResetAsync()
    {
        bool ok = await _hub.PostAsync("api/sessions/reset", "{}").ConfigureAwait(false);
        Logged?.Invoke(ok ? "Session counters reset" : "Session reset failed (hub off, or the route is not there yet)");
        return ok;
    }

    /// <summary>Toggle: pause when running, resume when paused (state follows the hub's "session" event; unknown counts as running).</summary>
    public bool Paused { get; set; }
    public async Task<bool> TogglePauseAsync()
    {
        bool pause = !Paused;
        bool ok = await _hub.PostAsync(pause ? "api/sessions/pause" : "api/sessions/resume", "{}").ConfigureAwait(false);
        Logged?.Invoke(ok ? (pause ? "Session paused: EXP, drops and time stop counting" : "Session resumed") : (pause ? "Pause failed" : "Resume failed") + " (hub off, or the route is not there yet)");
        return ok;
    }

    /// <summary>The inventory is open and shows this much meso: send it once per change so the hub can work out the gain since the last read.</summary>
    public async Task<bool> SendMesoAsync(double meso)
    {
        if (meso < 0 || Math.Abs(meso - _lastMeso) < 0.5) return true;
        bool ok = await _hub.PostAsync("api/sessions/meso", "{\"meso\":" + ((long)meso).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}").ConfigureAwait(false);
        if (ok) _lastMeso = meso;
        Logged?.Invoke(ok ? $"Meso read sent: {(long)meso:N0}" : "Meso read failed (hub off, or the route is not there yet)");
        return ok;
    }
}
