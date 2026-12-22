using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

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
    public event Action<OverlayDesign>? HpMpDesign;
    public event Action<LivePreview>? Live;
    public event Action<KeyRequest>? KeyAsked;
    /// <summary>A new HP / MP / EXP reading (raw JSON, the same shape as api/vitals/state), pushed the moment the page posts it.</summary>
    public event Action<string>? Vitals;
    /// <summary>The HP/MP alert config the web app saved (raw JSON).</summary>
    public event Action<string>? HpMp;
    public event Action<string>? HotkeysChanged;
    /// <summary>The page saw the inventory open with this much meso.</summary>
    public event Action<double>? Meso;
    /// <summary>The hub says the training session is paused (true) or running (false).</summary>
    public event Action<bool>? SessionPaused;

    public bool IsConnected { get; private set; }

    public void Start() => _loop ??= Task.Run(() => RunAsync(_cts.Token));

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
            SetConnected(false);
            try { await Task.Delay(1000, ct).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
        }
    }

    private void SetConnected(bool on)
    {
        if (IsConnected == on) return;
        IsConnected = on; Connected?.Invoke(on);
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
                case "hpmpdesign": if (JsonSerializer.Deserialize(data, Json.Default.OverlayDesign) is { } hd) HpMpDesign?.Invoke(hd); break;
                case "design": if (JsonSerializer.Deserialize(data, Json.Default.OverlayDesign) is { } d) Design?.Invoke(d); break;
                case "session": { using var sd = JsonDocument.Parse(data); if (sd.RootElement.TryGetProperty("paused", out var pv) && pv.ValueKind is JsonValueKind.True or JsonValueKind.False) SessionPaused?.Invoke(pv.GetBoolean()); break; }
                case "vitals": Vitals?.Invoke(data); break;
                case "hpmp": HpMp?.Invoke(data); break;
                case "hotkeys": HotkeysChanged?.Invoke(data); break;
                case "inventory": { using var jd = JsonDocument.Parse(data); if (jd.RootElement.TryGetProperty("meso", out var mv) && mv.ValueKind == JsonValueKind.Number) Meso?.Invoke(mv.GetDouble()); break; }
                case "sendkey": if (JsonSerializer.Deserialize(data, Json.Default.KeyRequest) is { } kr) KeyAsked?.Invoke(kr); break;
                case "live": if (JsonSerializer.Deserialize(data, Json.Default.LivePreview) is { } lv) Live?.Invoke(lv); break;
            }
        }
        catch (JsonException) { /* a malformed event is skipped */ }
    }

    /// <summary>The hub's local write token (file written by the hub in the user data folder); empty when it is not there yet.</summary>
    private static string WriteToken()
    {
        try
        {
            var root = Environment.GetEnvironmentVariable("MSC_DATA_ROOT");
            foreach (var f in root is { Length: > 0 } ? new[] { Path.Combine(root, "write-token") } : TokenCandidates()) if (File.Exists(f)) return File.ReadAllText(f).Trim();
        }
        catch (IOException) { }
        return "";
    }

    private static IEnumerable<string> TokenCandidates()
    {
        // default data root: the "userdata" folder next to the web-apps folder; walk up from the program to find it
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            yield return Path.Combine(d.FullName, "userdata", "write-token");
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
        try { return await _http.GetFromJsonAsync("api/overlay", Json.Default.OverlayDoc, _cts.Token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { return null; }
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        if (_loop is not null) { try { await _loop.ConfigureAwait(false); } catch (OperationCanceledException) { } }
        _http.Dispose(); _stream.Dispose(); _cts.Dispose();
    }
}
