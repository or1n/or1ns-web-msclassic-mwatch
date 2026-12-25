using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MWatch.Aura;

namespace MWatch.Services;

/// <summary>
/// The link to the local MSClassic hub (127.0.0.1 only). One long Server-Sent Events stream brings every change of the Maple Watch page,
/// the start-key arming and the alerts at once; small POSTs send commands back. If the hub is not running it retries every second.
/// </summary>
public sealed class HubClient : IAsyncDisposable
{
    /// <summary>Where the hub is. MSC_HUB_ORIGIN overrides it (a domain or another port later); the default is this PC.</summary>
    public static readonly Uri Base = new((Environment.GetEnvironmentVariable("MSC_HUB_ORIGIN") ?? "http://127.0.0.1:8770").TrimEnd('/') + "/");
    /// <summary>Base without the trailing slash, for building address strings.</summary>
    public static string Origin => Base.GetLeftPart(UriPartial.Authority);
    private readonly HttpClient _http = new() { BaseAddress = Base, Timeout = TimeSpan.FromSeconds(3) };
    private readonly HttpClient _stream = new() { BaseAddress = Base, Timeout = Timeout.InfiniteTimeSpan };
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    public event Action<PageState>? State;
    public event Action<ArmInfo>? Arm;
    public event Action<OverlayAlert>? Alert;
    public event Action<bool>? Connected;
    public event Action<OverlayDesign>? Design;
    public event Action<LivePreview>? Live;
    public event Action<KeyRequest>? KeyAsked;
    /// <summary>A new HP / MP / EXP reading (raw JSON, the same shape as api/vitals/state), pushed the moment the page posts it.</summary>
    public event Action<string>? Vitals;
    /// <summary>A sound the page asks MWatch to play in its place (raw JSON).</summary>
    public event Action<string>? Sound;
    /// <summary>The HP/MP alert config the web app saved (raw JSON).</summary>
    public event Action<string>? HpMp;
    public event Action<string>? HotkeysChanged;
    /// <summary>The hub says the training session is paused (true) or running (false).</summary>
    public event Action<bool>? SessionPaused;

    /// <summary>A v4 overlay document was loaded (null: the hub only speaks v2, the old alert design is used).</summary>
    public event Action<ElementDoc?>? ElementsLoaded;
    /// <summary>The rev of the overlay document MWatch uses now (shown on the page as "MWatch has it").</summary>
    public int ElementRev { get; private set; } = -1;
    private readonly SemaphoreSlim _reload = new(1, 1);
    private volatile bool _again;

    public bool IsConnected { get; private set; }

    public void Start() { _loop ??= Task.Run(() => RunAsync(_cts.Token)); _poll ??= Task.Run(() => PollAsync(_cts.Token)); }
    private Task? _poll;

    /// <summary>Safety net next to the "overlayconfig" event: every 20 s the rev is compared again, so a missed event never leaves an old overlay up.</summary>
    private async Task PollAsync(CancellationToken ct)
    {
        try { while (true) { await Task.Delay(20000, ct).ConfigureAwait(false); if (IsConnected) await ReloadElementsAsync(false).ConfigureAwait(false); } }
        catch (OperationCanceledException) { }
    }

    private async Task<string?> GetTextAsync(string path)
    {
        try { return await _http.GetStringAsync(path, _cts.Token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return null; }
    }

    /// <summary>Loads GET api/overlay and parses it as v4; when that fails (old hub, v2 file) the event gets null and the v2 design path stays in charge.
    /// Unless <paramref name="force"/>, a document with the rev already in use is ignored.</summary>
    public async Task ReloadElementsAsync(bool force)
    {
        if (!await _reload.WaitAsync(0).ConfigureAwait(false)) { _again = true; return; }   // one reload at a time; it runs once more when the running one is done
        try
        {
            // v4 (the hub's default), else v3 migrated here, else null (a v2-only hub: the old alert and vitals windows stay in charge)
            if (await GetTextAsync("api/overlay").ConfigureAwait(false) is not { } t4) return;   // hub not reachable: keep what is shown
            var doc = ElementDoc.Parse(t4);
            if (doc is null && await GetTextAsync("api/overlay?v=3").ConfigureAwait(false) is { } v3 && ElementMigrate.FromV3Merged(v3) is { } mig) doc = ElementDoc.Parse(mig.ToJsonString());
            if (doc is not null && !force && doc.Rev == ElementRev) return;
            ElementRev = doc?.Rev ?? -1;
            ElementsLoaded?.Invoke(doc);
        }
        finally { _reload.Release(); if (_again) { _again = false; _ = ReloadElementsAsync(false); } }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, "api/mwatch/events?for=app");
                req.Headers.Accept.ParseAdd("text/event-stream");
                using var res = await _stream.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                res.EnsureSuccessStatusCode();
                SetConnected(true);
                await using var body = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                using var reader = new StreamReader(body, Encoding.UTF8);
                string ev = "message"; var data = new StringBuilder();
                while (!ct.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line is null) break;                                  // hub restarted
                    if (line.Length == 0) { Dispatch(ev, data.ToString()); ev = "message"; data.Clear(); continue; }
                    if (line.StartsWith(':')) continue;                       // keep-alive
                    if (line.StartsWith("event:", StringComparison.Ordinal)) ev = line[6..].Trim();
                    else if (line.StartsWith("data:", StringComparison.Ordinal)) data.Append(line[5..].TrimStart());
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException) { }
            catch (Exception ex) { Log($"event stream: {ex.GetType().Name}: {ex.Message}"); }   // whatever it was, connect again
            SetConnected(false);
            try { await Task.Delay(1000, ct).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
        }
    }

    private void SetConnected(bool on)
    {
        if (IsConnected == on) return;
        IsConnected = on;
        try { Connected?.Invoke(on); }
        catch (Exception ex) { Log($"connect handler: {ex.GetType().Name}: {ex.Message}"); }
    }

    private int _logged;
    /// <summary>The first errors of a run go to %LOCALAPPDATA%\MWatch\errors.log.</summary>
    private void Log(string text)
    {
        if (Interlocked.Increment(ref _logged) > 50) return;
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MWatch"); Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "errors.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void Dispatch(string ev, string data)
    {
        if (data.Length == 0) return;
        try
        {
            switch (ev)
            {
                case "state": if (JsonSerializer.Deserialize(data, Json.Default.PageState) is { } s) State?.Invoke(s); break;
                case "arm": if (JsonSerializer.Deserialize(data, Json.Default.ArmInfo) is { } a) Arm?.Invoke(a); break;
                case "alert": if (JsonSerializer.Deserialize(data, Json.Default.OverlayAlert) is { } al) Alert?.Invoke(al); break;
                case "design": if (JsonSerializer.Deserialize(data, Json.Default.OverlayDesign) is { } d) Design?.Invoke(d); break;
                case "overlayconfig": { using var od = JsonDocument.Parse(data); if (od.RootElement.TryGetProperty("rev", out var rv) && rv.ValueKind == JsonValueKind.Number && rv.GetInt32() != ElementRev) _ = ReloadElementsAsync(false); break; }
                case "session": { using var sd = JsonDocument.Parse(data); if (sd.RootElement.TryGetProperty("paused", out var pv) && pv.ValueKind is JsonValueKind.True or JsonValueKind.False) SessionPaused?.Invoke(pv.GetBoolean()); break; }
                case "vitals": Vitals?.Invoke(data); break;
                case "sound": Sound?.Invoke(data); break;
                case "hpmp": HpMp?.Invoke(data); break;
                case "hotkeys": HotkeysChanged?.Invoke(data); break;
                case "sendkey": if (JsonSerializer.Deserialize(data, Json.Default.KeyRequest) is { } kr) KeyAsked?.Invoke(kr); break;
                case "live": if (JsonSerializer.Deserialize(data, Json.Default.LivePreview) is { } lv) Live?.Invoke(lv); break;
            }
        }
        catch (Exception ex) { Log($"event {ev} skipped: {ex.GetType().Name}: {ex.Message}"); }   // one bad event never ends the stream
    }

    /// <summary>The hub's local write token (file written by the hub in the user data folder); empty when it is not there yet.</summary>
    private static string WriteToken()
    {
        try
        {
            foreach (var file in TokenPaths.Candidates(Environment.GetEnvironmentVariable("MSC_DATA_ROOT"), AppContext.BaseDirectory))
                if (File.Exists(file)) return File.ReadAllText(file).Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        return "";
    }

    public async Task<bool> PostAsync(string path, string json)
    {
        try
        {
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = content };
            if (WriteToken() is { Length: > 0 } tok) req.Headers.TryAddWithoutValidation("X-MSC-Token", tok);
            using var r = await _http.SendAsync(req, _cts.Token).ConfigureAwait(false);
            return r.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return false; }
    }

    public Task<bool> CommandAsync(string cmd, int? i = null) =>
        PostAsync("api/mwatch/command", i is null ? $"{{\"cmd\":\"{cmd}\"}}" : $"{{\"cmd\":\"{cmd}\",\"i\":{i}}}");
    public Task<bool> PressAsync() => PostAsync("api/mwatch/press", "{}");
    public Task<bool> TestAlertAsync() => PostAsync("api/overlay/alert", "{\"text\":\"Recast Test\"}");
    public Task<bool> OpenFolderAsync(string? session) => PostAsync("api/mwatch/open", $"{{\"session\":\"{JsonEncodedText.Encode(session ?? "")}\"}}");

    public async Task<string?> HotkeysConfigAsync()
    {
        try { using var r = await _http.GetAsync("api/hotkeys", _cts.Token).ConfigureAwait(false); return r.IsSuccessStatusCode ? await r.Content.ReadAsStringAsync(_cts.Token).ConfigureAwait(false) : null; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return null; }
    }

    public async Task<string?> HpMpConfigAsync()
    {
        try { using var r = await _http.GetAsync("api/alerts/hpmp", _cts.Token).ConfigureAwait(false); return r.IsSuccessStatusCode ? await r.Content.ReadAsStringAsync(_cts.Token).ConfigureAwait(false) : null; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return null; }
    }

    public async Task<OverlayDoc?> DesignAsync()
    {
        try { return await _http.GetFromJsonAsync("api/overlay?v=2", Json.Default.OverlayDoc, _cts.Token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { return null; }
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        if (_loop is not null) { try { await _loop.ConfigureAwait(false); } catch (OperationCanceledException) { } }
        _http.Dispose(); _stream.Dispose(); _cts.Dispose();
    }
}
