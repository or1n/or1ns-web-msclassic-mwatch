using MWatch.Services;
using MWatch.ViewModels;
using H.NotifyIcon;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Media;
using WinRT.Interop;

namespace MWatch;

public sealed partial class MainWindow : Window
{
    public MainViewModel Vm { get; }
    private readonly IntPtr _hwnd;
    private readonly KeyWatcher _keys;
    private readonly TaskbarIcon _tray;
    private bool _exiting;

    public MainWindow(MainViewModel vm)
    {
        Vm = vm;
        InitializeComponent();
        _hwnd = WindowNative.GetWindowHandle(this);

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "mwatch.ico"));
        // a fixed size from the content: the Windows display scale times the app scale (title bar slider); not resizable
        _dpi = Win32.GetDpiForWindow(_hwnd) / 96.0; if (_dpi <= 0) _dpi = 1;
        if (AppWindow.Presenter is OverlappedPresenter p) { p.IsResizable = false; p.IsMaximizable = false; }
        FitWindow(true);

        // the start key: Raw Input to this window, also while the game has focus
        _keys = new KeyWatcher(_hwnd);
        _keys.Pressed += () => DispatcherQueue.TryEnqueue(Vm.OnStartKey);
        Vm.Keys = _keys;

        // tray icon with a native menu at the pointer
        var menu = new Cmd(ShowMenu);
        _tray = new TaskbarIcon { ToolTipText = "MWatch", NoLeftClickDelay = true, LeftClickCommand = new Cmd(ShowWindow), RightClickCommand = menu };
        var ico = Path.Combine(AppContext.BaseDirectory, "Assets", "mwatch.ico");
        if (File.Exists(ico)) _tray.Icon = new System.Drawing.Icon(ico);
        _tray.ForceCreate();

        AppWindow.Closing += (_, e) =>
        {
            if (!_exiting && Vm.CloseToTray) { e.Cancel = true; AppWindow.Hide(); }
        };
        Closed += (_, _) => { _keys.Dispose(); _tray.Dispose(); };
        Body.SizeChanged += (_, _) => FitWindow(false);
        Vm.LookChanged += ApplyLook;
        Root.Loaded += (_, _) => ApplyLook();
        bool sized = false;
        Activated += (_, _) =>
        {
            if (sized) return; sized = true;
            Relayout(1000);
            FitWindow(true);
            StartCursor(_dpi);
        };
    }

    private double _dpi = 1;
    private int _lastW, _lastH;
    /// <summary>Sizes the window to the whole content (no scrolling), scaled by Windows and the app scale; kept inside the screen.</summary>
    private void FitWindow(bool center)
    {
        Body.Measure(new Windows.Foundation.Size(1000, double.PositiveInfinity));
        double contentH = Body.DesiredSize.Height > 0 ? Body.DesiredSize.Height : 900;
        double z = Vm.ZoomFactor * _dpi;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        // when the screen is too small, shrink the whole app to fit rather than cut it
        double fit = Math.Min(1, Math.Min(area.Width / (1000 * z), (area.Height - 48 * _dpi) / (contentH * z)));
        int w = (int)Math.Ceiling(1000 * z * fit), h = (int)Math.Ceiling(48 * _dpi + contentH * z * fit);
        Scaler.Width = w / _dpi; Scaler.Height = (h - 48 * _dpi) / _dpi;
        // a pixel or two of layout rounding must not resize the window: every resize redraws the whole window
        if (!center && Math.Abs(w - _lastW) <= 2 && Math.Abs(h - _lastH) <= 2) return;
        _lastW = w; _lastH = h;
        LogResize(w, h, contentH);
        var pos = AppWindow.Position;
        int x = center ? area.X + (area.Width - w) / 2 : Math.Clamp(pos.X, area.X, area.X + area.Width - w);
        int y = center ? area.Y + (area.Height - h) / 2 : Math.Clamp(pos.Y, area.Y, area.Y + area.Height - h);
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(x, y, w, h));
    }

    private int _resizes;
    /// <summary>The first 200 resizes of a run, to %LOCALAPPDATA%\\MWatch\\window.log: a window that keeps resizing shows up here.</summary>
    private void LogResize(int w, int h, double contentH)
    {
        if (++_resizes > 200) return;
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MWatch"); Directory.CreateDirectory(dir);
            var line = FormattableString.Invariant($"{DateTime.Now:HH:mm:ss.fff} {w}x{h} content {contentH:0.##}{Environment.NewLine}");
            if (_resizes == 1) File.WriteAllText(Path.Combine(dir, "window.log"), line); else File.AppendAllText(Path.Combine(dir, "window.log"), line);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void ThemeButton_Click(object sender, RoutedEventArgs e) => Vm.ToggleTheme();

    /// <summary>Status cards: four across on a wide window, two by two on a narrow one.</summary>
    private void Relayout(double width)
    {
        bool narrow = width < 860;
        StatusGrid.ColumnDefinitions.Clear(); StatusGrid.RowDefinitions.Clear();
        int cols = narrow ? 2 : 4;
        for (int c = 0; c < cols; c++) StatusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < 4 / cols; r++) StatusGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int k = 0; k < StatusGrid.Children.Count; k++)
        {
            var el = (FrameworkElement)StatusGrid.Children[k];
            Grid.SetColumn(el, k % cols); Grid.SetRow(el, k / cols);
        }
    }

    // ---- the MapleStory cursor: hover on something clickable, press, drag a slider, scroll ----
    private MapleCursor? _cursor;
    private bool _pressed;
    private void StartCursor(double dpi)
    {
        _cursor = new MapleCursor(_hwnd, dpi) { Enabled = Vm.MapleCursorOn };
        Vm.LookChanged += () => { if (_cursor != null) _cursor.Enabled = Vm.MapleCursorOn; };
        var end = DispatcherQueue.CreateTimer(); end.Interval = TimeSpan.FromMilliseconds(350); end.IsRepeating = false;
        end.Tick += (_, _) => _cursor?.Set("point");
        Root.AddHandler(UIElement.PointerMovedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) => { if (!_pressed) _cursor?.Set(StateFor(e.OriginalSource as DependencyObject)); Reapply(); }), true);
        Root.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) => { _pressed = true; _cursor?.Set(StateFor(e.OriginalSource as DependencyObject) == "pickup" ? "pickup" : "press"); }), true);
        Root.AddHandler(UIElement.PointerReleasedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) => { _pressed = false; _cursor?.Set(StateFor(e.OriginalSource as DependencyObject)); }), true);
        Root.AddHandler(UIElement.PointerWheelChangedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) => { _cursor?.Set(e.GetCurrentPoint(Root).Properties.IsHorizontalMouseWheel ? "scroll_h" : "scroll_v"); end.Stop(); end.Start(); }), true);
        // WinUI puts its arrow back after each pointer event: set the frame again once it is done
        void Reapply() { DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _cursor?.Apply()); }
        Root.AddHandler(UIElement.PointerEnteredEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => Reapply()), true);
        // WinUI makes some child windows later (popups, menus): hook them as they appear
        var rehook = DispatcherQueue.CreateTimer(); rehook.Interval = TimeSpan.FromSeconds(2); rehook.Tick += (_, _) => _cursor?.HookAll(); rehook.Start();
        Closed += (_, _) => { rehook.Stop(); _cursor?.Dispose(); };
    }
    private static string StateFor(DependencyObject? d)
    {
        for (; d != null; d = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(d))
        {
            switch (d)
            {
                case Slider or Microsoft.UI.Xaml.Controls.Primitives.Thumb: return "pickup";
                case Microsoft.UI.Xaml.Controls.Primitives.ButtonBase or ToggleSwitch or ComboBox or ListViewItem or Expander or Microsoft.UI.Xaml.Documents.Hyperlink: return "clickable";
                case TextBox or AutoSuggestBox: return "point";
            }
        }
        return "point";
    }

    /// <summary>Theme (Windows / light / dark, also for the caption buttons) and the content size.</summary>
    private void ApplyLook()
    {
        Root.RequestedTheme = Vm.Theme switch { 1 => ElementTheme.Light, 2 => ElementTheme.Dark, _ => ElementTheme.Default };
        bool dark = Root.ActualTheme == ElementTheme.Dark;
        var tb = AppWindow.TitleBar;
        tb.ButtonBackgroundColor = Colors.Transparent; tb.ButtonInactiveBackgroundColor = Colors.Transparent;
        tb.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
        tb.ButtonHoverBackgroundColor = dark ? Windows.UI.Color.FromArgb(24, 255, 255, 255) : Windows.UI.Color.FromArgb(24, 0, 0, 0);
        Vm.IsDark = Root.ActualTheme == ElementTheme.Dark; Vm.RefreshThemeIcon();
        FitWindow(false);
    }

    public void ShowWindow()
    {
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter p && p.State == OverlappedPresenterState.Minimized) p.Restore();
        Win32.SetForegroundWindow(_hwnd);
    }

    public void ExitApp() { _exiting = true; Close(); Application.Current.Exit(); }

    private void ShowMenu()
    {
        var items = new (string Text, Action Run)[]
        {
            ("Show MWatch", ShowWindow),
            ("Open Maple Watch page", () => Vm.OpenPageCommand.Execute(null)),
            ("Test alert", () => Vm.TestAlertCommand.Execute(null)),
            ($"Reset session counters ({Vm.ResetKeyLabel})", () => Vm.ResetSessionCommand.Execute(null)),
            ($"Pause / resume session ({Vm.PauseKeyLabel})", () => Vm.TogglePauseCommand.Execute(null)),
            ("Open recordings", () => Vm.OpenRecordingsCommand.Execute(null)),
            ("Report bug", () => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/or1n/or1ns-web-apps/issues/new?labels=bug&title=MWatch%3A%20") { UseShellExecute = true })),
            ("", () => { }),
            ("Exit", ExitApp),
        };
        ApplyMenuTheme();
        var m = Win32.CreatePopupMenu();
        for (int i = 0; i < items.Length; i++) Win32.AppendMenuW(m, items[i].Text.Length == 0 ? 0x800u : 0u, (UIntPtr)(i + 1), items[i].Text.Length == 0 ? null : items[i].Text);
        Win32.GetCursorPos(out var pt);
        Win32.SetForegroundWindow(_hwnd);
        int chosen = Win32.TrackPopupMenuEx(m, 0x2 | 0x100 | 0x80 | 0x20, pt.X, pt.Y, _hwnd, IntPtr.Zero);
        Win32.PostMessageW(_hwnd, 0, 0, 0);
        Win32.DestroyMenu(m);
        if (chosen > 0) items[chosen - 1].Run();
    }

    // Native popup menus follow dark mode only when the process opts in (uxtheme SetPreferredAppMode #135, FlushMenuThemes #136),
    // the same as the MSClassic tray. Follows MWatch's theme setting, or Windows.
    [System.Runtime.InteropServices.DllImport("uxtheme.dll", EntryPoint = "#135")] private static extern int SetPreferredAppMode(int mode);
    [System.Runtime.InteropServices.DllImport("uxtheme.dll", EntryPoint = "#136")] private static extern void FlushMenuThemes();
    private void ApplyMenuTheme()
    {
        bool dark = Vm.Theme switch { 1 => false, 2 => true, _ => Application.Current.RequestedTheme == ApplicationTheme.Dark };
        try { SetPreferredAppMode(dark ? 2 : 3); FlushMenuThemes(); } catch { }
    }

    // ---- game window picker: suggests the titles of open windows ----
    private void TitleBox_GotFocus(object sender, RoutedEventArgs e) => Suggest("");
    private void TitleBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput) Suggest(sender.Text);
    }
    private void TitleBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (args.ChosenSuggestion is string s) Vm.WindowTitle = s;
        else Suggest("");
    }
    private void Suggest(string filter)
    {
        var own = Title;
        if (TitleBox is not null) TitleBox.ItemsSource = Win32.WindowTitles().Where(t => t != own && (filter.Length == 0 || t.Contains(filter, StringComparison.OrdinalIgnoreCase))).Take(30).ToList();
    }

    // ---- small helpers used by x:Bind ----
    private static readonly SolidColorBrush Good = new(Windows.UI.Color.FromArgb(255, 63, 185, 122));
    private static readonly SolidColorBrush Bad = new(Windows.UI.Color.FromArgb(255, 229, 72, 77));
    private static readonly SolidColorBrush Idle = new(Windows.UI.Color.FromArgb(255, 138, 143, 152));
    public static Brush Light(bool ok) => ok ? Good : Bad;
    public static Brush ToneBrush(string tone) => tone switch { "on" => Good, "gone" => Bad, _ => Idle };
    public static Visibility Show(bool on) => on ? Visibility.Visible : Visibility.Collapsed;

    private sealed class Cmd(Action run) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => run();
    }
}
