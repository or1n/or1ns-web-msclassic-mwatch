using MWatch.Aura;
using System.Collections.ObjectModel;
using MWatch.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;

namespace MWatch.ViewModels;

/// <summary>One buff as the web app reports it.</summary>
public sealed partial class BuffRow : ObservableObject
{
    public int Index { get; init; }
    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial string Info { get; set; } = "";   // length and hotkey
    [ObservableProperty] public partial string Tone { get; set; } = "grey";   // on | grey | gone
    // the buff's real icon (the game's sprite from the hub or meowdb), not a captured picture
    [ObservableProperty] public partial Microsoft.UI.Xaml.Media.ImageSource? Icon { get; set; }
    public string? IconUrl { get; set; }
}

/// <summary>Everything the window shows. The web app is the source of truth; this mirrors it and sends commands back.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly HubClient _hub;
    private readonly AlertOverlay _overlay;
    private readonly ElementHost _aura;
    private volatile bool _v3;
    /// <summary>The aura lists of the Buffs and Vitals tabs.</summary>
    public AuraListModel Auras { get; private set; } = null!;
    private readonly AppSettings _settings;
    private readonly DispatcherQueue _ui;
    private readonly DispatcherQueueTimer _clock;
    private DateTime _lastState = DateTime.MinValue;

    public ObservableCollection<BuffRow> Buffs { get; } = [];

    [ObservableProperty] public partial bool HubOk { get; set; }
    [ObservableProperty] public partial string HubText { get; set; } = "Connecting…";
    [ObservableProperty] public partial bool PageOk { get; set; }
    [ObservableProperty] public partial string PageText { get; set; } = "Waiting for the page";
    [ObservableProperty] public partial bool GameOk { get; set; }
    [ObservableProperty] public partial string GameText { get; set; } = "Looking…";
    [ObservableProperty] public partial string Count { get; set; } = "";
    [ObservableProperty] public partial bool NeedsSharing { get; set; } = true;
    // the page is open (only sharing is missing): then do not offer to open it again
    [ObservableProperty] public partial bool PageClosed { get; set; } = true;
    [ObservableProperty] public partial string SetupMessage { get; set; } = "Open the Maple Watch page and share the MapleStory window to start.";
    [ObservableProperty] public partial string WindowTitle { get; set; } = "MapleStory";
    [ObservableProperty] public partial string GameExe { get; set; } = "";
    [ObservableProperty] public partial bool OverlayOn { get; set; }
    [ObservableProperty] public partial bool VitalsOn { get; set; }
    private readonly VitalsOverlay _vitals;
    partial void OnVitalsOnChanged(bool value) { if (_loading) return; _settings.VitalsOn = value; _settings.Save(); ApplyModes(); }
    [ObservableProperty] public partial bool CloseToTray { get; set; }
    [ObservableProperty] public partial bool StartWithWindows { get; set; }
    [ObservableProperty] public partial string LastAlert { get; set; } = "";
    [ObservableProperty] public partial int ThemeIndex { get; set; }
    [ObservableProperty] public partial double ZoomPct { get; set; } = 100;
    [ObservableProperty] public partial bool MapleCursorOn { get; set; } = true;
    partial void OnMapleCursorOnChanged(bool value) { if (_loading) return; _settings.MapleCursor = value; _settings.Save(); LookChanged?.Invoke(); }
    /// <summary>The window applies theme and zoom when these change.</summary>
    public event Action? LookChanged;
    public int Theme => ThemeIndex;
    public double ZoomFactor => Math.Clamp(ZoomPct, 70, 160) / 100.0;
    public string ZoomText => $"{Math.Round(ZoomPct)} %";
    /// <summary>Set by the window: whether the app shows dark now (also when it follows Windows).</summary>
    public bool IsDark { get; set; }
    public string ThemeGlyph => IsDark ? "" : "";
    public string ThemeText => IsDark ? "Switch to light" : "Switch to dark";
    public void ToggleTheme() { ThemeIndex = IsDark ? 1 : 2; }
    public void RefreshThemeIcon() { OnPropertyChanged(nameof(ThemeGlyph)); OnPropertyChanged(nameof(ThemeText)); }
    partial void OnThemeIndexChanged(int value) { if (_loading) return; _settings.Theme = value; _settings.Save(); LookChanged?.Invoke(); }
    partial void OnZoomPctChanged(double value) { OnPropertyChanged(nameof(ZoomText)); if (_loading) return; _settings.Zoom = (int)Math.Round(value); _settings.Save(); LookChanged?.Invoke(); }

    // ---- key sending (W3): off by default, per-rule allow list, rate limit, visible log, panic key Ctrl+Shift+Pause ----
    public KeySender Keys2 { get; } = new();
    [ObservableProperty] public partial bool KeySendOn { get; set; }
    [ObservableProperty] public partial string KeyRulesText { get; set; } = "";
    [ObservableProperty] public partial string KeyLog { get; set; } = "No key requests yet.";
    private static HashSet<string> ParseRules(string t) => t.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
    partial void OnKeySendOnChanged(bool value) { Keys2.ClearPanic(); Keys2.Enabled = value; }
    partial void OnKeyRulesTextChanged(string value) { Keys2.AllowedRules = ParseRules(value); if (_loading) return; _settings.KeyRules = value; _settings.Save(); }

    private bool _loading = true;

    // ---- HP / MP alerts and training sessions ----
    private readonly VitalAlerts _vitalAlerts;
    private readonly SessionLink _sessions;
    [ObservableProperty] public partial string SessionLog { get; set; } = "";
    [ObservableProperty] public partial string HpMpText { get; set; } = "Waiting for the alert settings from the Maple Watch page";
    private bool _resetKeyDown, _pauseKeyDown;
    [ObservableProperty] public partial bool SessionPaused { get; set; }
    [ObservableProperty] public partial string PauseButtonText { get; set; } = "Pause session (Ctrl+Shift+P)";
    [ObservableProperty] public partial string ResetButtonText { get; set; } = "Reset counters (Ctrl+Shift+R)";
    public Hotkeys Hot { get; } = new();
    public string ResetKeyLabel => Hot.Reset;
    public string PauseKeyLabel => Hot.Pause;
    [ObservableProperty] public partial string PauseStateText { get; set; } = "Running";
    [RelayCommand] public Task TogglePause() => Report(_sessions.TogglePauseAsync(), "Pause / resume");
    [RelayCommand] public Task ResetSession() => Report(_sessions.ResetAsync(), "Reset");
    // the Maple Watch page handles these keys itself while it is in front; doing it twice would undo it
    private static bool PageInFront() => MapleWatchPage.InFront(Win32.TitleOf(Win32.GetForegroundWindow()));

    // ---- what the last command did ----
    [ObservableProperty] public partial string ActionError { get; set; } = "";
    [ObservableProperty] public partial bool HasActionError { get; set; }
    private void ShowError(string text) => _ui.TryEnqueue(() => { ActionError = text; HasActionError = text.Length > 0; });
    private async Task Report(Task<bool> command, string what)
    {
        ShowError(await command.ConfigureAwait(false) ? "" : $"{what}: the hub refused it or is not reachable.");
    }

    public MainViewModel(HubClient hub, AlertOverlay overlay, VitalsOverlay vitals, AppSettings settings, ElementHost aura)
    {
        _hub = hub; _overlay = overlay; _vitals = vitals; _settings = settings; _aura = aura;
        VitalsOn = settings.VitalsOn; vitals.Enabled = VitalsOn;
        _ui = DispatcherQueue.GetForCurrentThread();
        WindowTitle = settings.WindowTitle; GameExe = settings.GameExe; Services.GameWindow.Wanted = settings.GameExe; OverlayOn = settings.OverlayOn; CloseToTray = settings.CloseToTray;
        StartWithWindows = AppSettings.StartWithWindows;
        MapleCursorOn = settings.MapleCursor;
        ThemeIndex = Math.Clamp(settings.Theme, 0, 2); ZoomPct = Math.Clamp(settings.Zoom, 70, 160);
        _overlay.GameTitle = WindowTitle; _overlay.Enabled = OverlayOn;
        KeyRulesText = settings.KeyRules; Keys2.GameTitle = WindowTitle;
        Keys2.Logged += () => _ui.TryEnqueue(() => KeyLog = string.Join("\n", Keys2.Log.Take(8)));
        Keys2.PanicStopped += () => _ui.TryEnqueue(() => KeySendOn = false);
        hub.KeyAsked += k => Task.Run(() => Keys2.Request(k.Rule ?? "", k.Key ?? ""));
        var panic = _ui.CreateTimer(); panic.Interval = TimeSpan.FromMilliseconds(100); panic.Tick += (_, _) => Keys2.PollPanic(); panic.Start();
        _loading = false;

        _vitalAlerts = new VitalAlerts(overlay); _sessions = new SessionLink(hub);
        _sessions.Logged += m => _ui.TryEnqueue(() => SessionLog = $"{DateTime.Now:HH:mm:ss}  {m}");
        hub.Vitals += j => { if (!_v3) _vitalAlerts.Push(j); };
        hub.State += s => { _vitals.OnState(s); if (!s.Sharing && !_v3) _overlay.Hide(null); };
        Auras = new AuraListModel(aura, settings, _ui); aura.Overlay.GameTitle = WindowTitle; aura.Overlay.Enabled = false;
        aura.ActiveChanged += v3 => { _v3 = v3; _vitalAlerts.Reset(); if (v3) _overlay.Hide(null); ApplyModes(); };
        aura.Overlay.Switches(OverlayOn, VitalsOn);
        hub.HpMp += j => { _vitalAlerts.SetConfig(j); _ui.TryEnqueue(() => HpMpText = "HP and MP alerts follow the Vitals tab of the Maple Watch page"); };
        hub.SessionPaused += p => { _sessions.Paused = p; _overlay.Paused = p; _ui.TryEnqueue(() => { SessionPaused = p; PauseButtonText = PauseText(p); PauseStateText = p ? "Paused: nothing is counted" : "Running"; }); };
        // quick reset hotkey (edge-triggered), polled with the panic key; the keys come from the hub and change without a restart
        hub.HotkeysChanged += j => Hot.SetConfig(j);
        Hot.Changed += () => { Keys2.PanicKey = Hot.Panic; _ui.TryEnqueue(RefreshKeyTexts); };
        panic.Tick += (_, _) => { bool d = Hotkeys.Of(Hot.Reset, Hotkeys.DefReset).IsDown(); if (d && !_resetKeyDown && !PageInFront()) _ = ResetSession(); _resetKeyDown = d; };
        // pause / resume toggle (edge-triggered)
        panic.Tick += (_, _) => { bool d = Hotkeys.Of(Hot.Pause, Hotkeys.DefPause).IsDown(); if (d && !_pauseKeyDown && !PageInFront()) _ = TogglePause(); _pauseKeyDown = d; };

        hub.Connected += on => _ui.TryEnqueue(() => { HubOk = on; HubText = on ? "Connected · " + HubClient.Base.Authority : "Not running: start the MSClassic tray"; _vitals.Connected(on); if (!on) { _vitalAlerts.Reset(); _overlay.Hide(null); }
            if (on) { GameFont.Retry(); _ = Icons.WarmGamePicturesAsync(); _ = LoadDesignAsync(); _ = LoadHpMpAsync(); _ = LoadHotkeysAsync(); } });
        hub.State += s => _ui.TryEnqueue(() => Apply(s));
        hub.Design += d => _overlay.SetDesign(d);
        hub.Live += lv => _overlay.Live(lv);
        // alerts go straight to the overlay thread from the stream (not through the window's queue, which can be busy); only the label waits for the window
        hub.Alert += al => { if (_v3) return; if (al.Clear) { _overlay.Hide(al.Buff); return; } if (string.IsNullOrEmpty(al.Text)) return; _overlay.Show(al.Text!, al.Buff, al.Icon, al.Key, al.Hold); _ui.TryEnqueue(() => LastAlert = al.Text); };

        _clock = _ui.CreateTimer();
        _clock.Interval = TimeSpan.FromMilliseconds(500);
        _clock.Tick += (_, _) => { _vitalAlerts.Expire(Environment.TickCount64); Tick(); };
        _clock.Start();
    }

    private string PauseText(bool paused) => (paused ? "Resume session (" : "Pause session (") + Hot.Pause + ")";
    private void RefreshKeyTexts() { PauseButtonText = PauseText(SessionPaused); ResetButtonText = $"Reset counters ({Hot.Reset})"; }
    private async Task LoadHotkeysAsync() { if (await _hub.HotkeysConfigAsync() is { } j) Hot.SetConfig(j); }

    private async Task LoadHpMpAsync()
    {
        if (await _hub.HpMpConfigAsync() is { } j) { _vitalAlerts.SetConfig(j); _ui.TryEnqueue(() => HpMpText = "HP and MP alerts follow the Vitals tab of the Maple Watch page"); }
        else _ui.TryEnqueue(() => HpMpText = "HP and MP alert settings not available from the hub yet");
    }

    private async Task LoadDesignAsync() { var doc = await _hub.DesignAsync(); _overlay.SetDesign(doc?.Design); }

    private void Tick()
    {
        bool page = HubOk && (DateTime.UtcNow - _lastState).TotalSeconds < 6;
        if (!page && !PageClosed && !_v3) _overlay.Hide(null);   // the page went: its held alerts go with it
        PageClosed = !page;
        if (!page) { PageOk = false; PageText = HubOk ? "Not open" : "-"; NeedsSharing = true; SetupMessage = HubOk ? "Open the Maple Watch page and share the MapleStory window to start." : "The hub is not running. Start the MSClassic tray."; }
        GameOk = _overlay.GameFound;
        var pick = GameOk ? Services.GameWindow.Describe(_overlay.Game, _settings.WindowTitle) : null;
        GameText = pick is null ? $"No {(GameExe.Length > 0 ? GameExe : "MapleStory Classic")} window with \"{WindowTitle}\" in its title"
            : $"{(OverlayOn ? "Alerts shown over" : "Overlay off; found")} \"{pick.Title}\" ({pick.Exe}{(pick.Rank < 2 ? ", folder not readable" : "")}, {pick.Width}×{pick.Height}{(pick.Class.Length > 0 ? ", " + pick.Class : "")})";
        ReportGame(pick);
    }

    private string _sentGame = "";
    private long _sentGameAt;
    /// <summary>Tells the Maple Watch page which window is the game (title, size and window number), so it can check what is shared.</summary>
    private void ReportGame(Services.GamePick? pick)
    {
        if (!HubOk) { _sentGame = ""; return; }
        var json = pick is null ? "{\"found\":false}"
            : $"{{\"found\":true,\"hwnd\":{(long)pick.Window},\"title\":\"{System.Text.Json.JsonEncodedText.Encode(pick.Title)}\",\"exe\":\"{System.Text.Json.JsonEncodedText.Encode(pick.Exe)}\",\"w\":{pick.Width},\"h\":{pick.Height}}}";
        if (json == _sentGame && Environment.TickCount64 - _sentGameAt < 5000) return;
        _sentGame = json; _sentGameAt = Environment.TickCount64;
        _ = _hub.PostAsync("api/mwatch/window", json);
    }

    private void Apply(PageState s)
    {
        if (s.At != 0)   // At 0: the hub replays the saved buff list, no page is open
        {
            _lastState = DateTime.UtcNow;
            PageClosed = false;
            PageOk = s.Sharing;
            PageText = s.Sharing ? $"Watching · preset {s.Preset}" : "Open, not sharing the game";
            NeedsSharing = !s.Sharing;
            if (!s.Sharing) SetupMessage = "The Maple Watch page is open. Press \"Share the MapleStory window\" there.";
        }
        Count = s.Count ?? "";

        if (s.Buffs is { } bl) Services.Icons.Warm(bl.Select(b => b.Icon));
        // buffs, updated in place so the scroll position stays
        var list = s.Buffs ?? [];
        while (Buffs.Count > list.Count) Buffs.RemoveAt(Buffs.Count - 1);
        for (int k = 0; k < list.Count; k++)
        {
            var b = list[k];
            if (k >= Buffs.Count || Buffs[k].Index != b.I) { if (k < Buffs.Count) Buffs.RemoveAt(k); Buffs.Insert(k, new BuffRow { Index = b.I }); }
            var row = Buffs[k];
            row.Name = b.Name; row.Status = b.Status ?? ""; row.Tone = b.Cls ?? "grey";
            var url = Icons.Full(b.Icon);
            if (url != row.IconUrl) { row.IconUrl = url; try { row.Icon = url is null ? null : new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(url)); } catch { row.Icon = null; } }
            row.Info = (b.Duration > 0 ? (b.Duration >= 60 ? $"{b.Duration / 60} min{(b.Duration % 60 > 0 ? $" {b.Duration % 60} s" : "")}" : $"{b.Duration} s") : "length unknown") + (string.IsNullOrEmpty(b.Hotkey) ? "" : $" · hotkey {(b.Hotkey == " " ? "Space" : b.Hotkey)}");
        }
    }

    [RelayCommand] private async Task TestAlert()
    {
        if (!_v3) { await Report(_hub.TestAlertAsync(), "Test alert"); return; }
        // with the element overlay the alert elements are the alerts: fire one of them
        var alerts = _aura.Doc?.Elements.Where(e => e.IsAlert && e.On && !_settings.AuraOff.Contains(e.Id)).ToList() ?? [];
        var pick = alerts.FirstOrDefault(e => e.Trigger?.Source == "buff") ?? alerts.FirstOrDefault();
        if (pick is null) { ShowError("Test alert: no alert element is switched on."); return; }
        if (!OverlayOn) { ShowError("Test alert: \"Show alerts over the game\" is off."); return; }
        if (!_aura.Overlay.GameFound) { ShowError("Test alert: the game window was not found."); return; }
        _aura.Overlay.TestFire(pick.Id); ShowError("");
    }

    [RelayCommand] private static void OpenPage() => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(new Uri(HubClient.Base, "maple-watch/").ToString()) { UseShellExecute = true });
    [RelayCommand] private static void OpenDesigner() => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(new Uri(HubClient.Base, "maple-watch/overlay.html").ToString()) { UseShellExecute = true });

    partial void OnWindowTitleChanged(string value) { if (_loading) return; _settings.WindowTitle = value.Trim(); _settings.Save(); _overlay.GameTitle = _settings.WindowTitle; _aura.Overlay.GameTitle = _settings.WindowTitle; _aura.Overlay.ResetGame(); Keys2.GameTitle = _settings.WindowTitle; _vitals.GameTitle = _settings.WindowTitle; _vitals.ResetGame(); _overlay.ResetGame(); }
    partial void OnGameExeChanged(string value) { if (_loading) return; _settings.GameExe = value.Trim(); _settings.Save(); Services.GameWindow.Wanted = _settings.GameExe; _overlay.ResetGame(); _vitals.ResetGame(); _aura.Overlay.ResetGame(); }
    partial void OnOverlayOnChanged(bool value) { if (_loading) return; _settings.OverlayOn = value; _settings.Save(); ApplyModes(); }
    partial void OnCloseToTrayChanged(bool value) { if (_loading) return; _settings.CloseToTray = value; _settings.Save(); }
    /// <summary>The element window when a v3/v4 document is in use, else the old alert and vitals windows. The alert window stays on for the PAUSED badge.</summary>
    private void ApplyModes() { _overlay.Enabled = OverlayOn; _vitals.Enabled = VitalsOn && !_v3; _aura.Overlay.Switches(OverlayOn, VitalsOn); _aura.Overlay.Enabled = (OverlayOn || VitalsOn) && _v3; }
    partial void OnStartWithWindowsChanged(bool value) { if (!_loading) AppSettings.StartWithWindows = value; }
}
