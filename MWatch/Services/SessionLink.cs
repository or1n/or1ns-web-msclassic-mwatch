namespace MWatch.Services;

/// <summary>Training-session commands to the hub: reset and pause. Defensive: a missing route (404) or a stopped hub is logged, never thrown.</summary>
public sealed class SessionLink
{
    private readonly HubClient _hub;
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
}
