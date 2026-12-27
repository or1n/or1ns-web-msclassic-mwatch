using MWatch.Services;
using MWatch.ViewModels;

namespace MWatch;

/// <summary>
/// MWatch: one instance per user. A second start brings the open window to the front.
/// Started with --tray (Start with Windows) it stays in the tray until you open it.
/// </summary>
public partial class App : Application
{
    private const string InstanceName = "or1n.MWatch";
    private Mutex? _single;
    private EventWaitHandle? _showSignal;
    private MainWindow? _window;
    private HubClient? _hub;
    private AlertOverlay? _overlay;
    private VitalsOverlay? _vitals;
    private MWatch.Aura.ElementHost? _aura;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _single = new Mutex(true, InstanceName, out bool first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".show");
        // a restart as administrator waits for the old copy to close
        if (!first && Environment.GetCommandLineArgs().Contains("--elevated"))
        {
            try { first = _single.WaitOne(8000); } catch (AbandonedMutexException) { first = true; }
        }
        if (!first) { _showSignal.Set(); Exit(); return; }

        RegisterLink();
        var settings = AppSettings.Load();
        _hub = new HubClient();
        _overlay = new AlertOverlay();
        _vitals = new VitalsOverlay();
        _aura = new MWatch.Aura.ElementHost(_hub, settings);
        var vm = new MainViewModel(_hub, _overlay, _vitals, settings, _aura);
        _window = new MainWindow(vm);
        _window.Closed += async (_, _) => { _overlay.Dispose(); _vitals.Dispose(); _aura.Dispose(); await _hub.DisposeAsync(); };

        // a second start asks this one to show its window
        var ui = _window.DispatcherQueue;
        new Thread(() => { while (_showSignal.WaitOne()) ui.TryEnqueue(_window.ShowWindow); }) { IsBackground = true, Name = "MWatch show signal" }.Start();

        _hub.Vitals += _vitals.Push;
        _hub.Start();
        bool tray = Environment.GetCommandLineArgs().Contains("--tray", StringComparer.OrdinalIgnoreCase);
        if (!tray) _window.Activate();
        else _window.AppWindow.Hide();
        _ = UpdateAsync(tray);
    }

    /// <summary>Asks GitHub once per launch for the newest release; when it is newer, update.ps1 installs it in its own window.
    /// Offline or any error: keep running this version.</summary>
    private static async Task UpdateAsync(bool tray)
    {
        try
        {
            var script = Path.Combine(AppContext.BaseDirectory, "update.ps1");
            if (!File.Exists(script)) return;
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("MWatch");
            var json = await http.GetStringAsync("https://api.github.com/repos/or1n/or1ns-web-msclassic-mwatch/releases/latest");
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (!UpdateCheck.Newer(typeof(App).Assembly.GetName().Version, doc.RootElement.GetProperty("tag_name").GetString())) return;
            var start = new System.Diagnostics.ProcessStartInfo("powershell") { UseShellExecute = false };
            foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "RemoteSigned", "-File", script }) start.ArgumentList.Add(a);
            if (tray) start.ArgumentList.Add("-Tray");
            using var p = System.Diagnostics.Process.Start(start);
        }
        catch { }
    }

    /// <summary>mwatch:// links (and bwatcher://, the old name, kept for one release) (the "Open MWatch" button on the Maple Watch page) start or show this app. Current user only.</summary>
    private static void RegisterLink()
    {
        try
        {
            var exe = Environment.ProcessPath; if (exe is null) return;
            foreach (var scheme in new[] { "mwatch", "bwatcher" })
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + scheme);
                k.SetValue("", "URL:MWatch"); k.SetValue("URL Protocol", "");
                using var c = k.CreateSubKey(@"shell\open\command");
                c.SetValue("", $"\"{exe}\" \"%1\"");
            }
        }
        catch { }
    }
}
