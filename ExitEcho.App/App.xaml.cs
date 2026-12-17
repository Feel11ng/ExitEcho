using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ExitEcho.App.Localization;
using ExitEcho.Core;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using MessageBox = System.Windows.MessageBox;

namespace ExitEcho.App;

public partial class App : System.Windows.Application, ITrayView
{
    private readonly TrayHost _host;
    private readonly bool _standalone;
    // Embedded windows can use the same pause/resume path without owning the system tray.
    public App() : this(new TrayHost())
    {
        _standalone = true;
        _host.Attach(this);
    }
    internal App(TrayHost host) { _host = host; _settings = host.Settings; }

    private readonly HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);
    private readonly ObservableCollection<IgnoredRule> _ignoredItems = [];
    private string? _ignoredLoadError;
    private readonly List<NotificationWindow> _notifications = [];
    private readonly List<LeftoverEvent> _pendingNotifications = [];
    private string? _notificationScreenName;
    private HistoryStore? _loadedHistory;
    private HistoryStore _history => _loadedHistory ??= new();
    private bool _visualsReady;
    private readonly ConditionalWeakTable<LeftoverEvent, StrongBox<Guid>> _historyIds = new();
    private readonly AppSettings _settings;
    private MainWindow? _main;
    private HistoryWindow? _historyWindow;
    private SettingsWindow? _settingsWindow;
    private Forms.NotifyIcon? _tray;
    private System.Windows.Threading.DispatcherTimer? _trayClickTimer;
    private System.Drawing.Icon? _trayIcon;
    private MemoryStream? _trayIconStream;
    private Forms.ToolStripMenuItem? _pauseMenuItem;
    private Forms.ToolStripMenuItem? _openMenuItem;
    private Forms.ToolStripMenuItem? _settingsMenuItem;
    private Forms.ToolStripMenuItem? _exitMenuItem;
    private CancellationTokenSource? _monitorCancellation => _host.Cancellation;
    private PassiveMonitor? _activeMonitor => _host.Monitor;
    private bool _ownsInstanceMutex => !_standalone;
    private bool _paused => _host.IsPaused;
    private bool _exiting;
    private int _monitorGeneration => _host.Generation;
    private int _eventCount;
    private bool _lightTheme = true;
    private long _lastTrayDoubleClickAt = -1;

    internal bool IsExiting => _exiting;
    internal bool IsPaused => _paused;
    internal int EventCount => _eventCount;
    internal ObservableCollection<IgnoredRule> IgnoredApps => _ignoredItems;
    internal ObservableCollection<HistoryEntry> HistoryEntries => _history.Entries;
    internal AppSettings Settings => _settings;

    internal void ApplyWindowTheme(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;
        var dark = _lightTheme ? 0 : 1;
        if (DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int)) != 0)
            DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
        var rounded = 2;
        DwmSetWindowAttribute(handle, 33, ref rounded, sizeof(int));
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (_standalone) return;
        _playing = _host.Playing;
        if (!_host.Native) Loc.LoadTrayLanguage(_settings.Language);

        try
        {
            foreach (var rule in IgnoreStore.Load(IgnoredFile, LegacyIgnoredFile))
            {
                if (!rule.IsProcess)
                    _ignored.Add(rule.AppName);
                _ignoredItems.Add(rule);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            _ignoredLoadError = exception.Message;
            MessageBox.Show(Loc.Format("IgnoredLoadFailed", exception.Message), Loc.Get("Brand"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        if (_host.NeedsFallback)
        {
            Loc.LanguageChanged += UpdateMenuLocalization;
            InitializeTray();
            CreateMenu();
        }
        _host.Attach(this);
        if (_host.Native) ListenNative();
        else ScheduleTrayIdle();
    }

    void ITrayView.Post(Action action) => Dispatcher.InvokeAsync(action);
    void ITrayView.ShowDashboard(bool settings)
    {
        if (settings) OpenSettings();
        else OpenMain();
    }
    void ITrayView.Found(LeftoverEvent item) => Review(item);
    void ITrayView.PlayingChanged(bool value) => SetPlaying(value);
    void ITrayView.Quit() => ExitApplication();
    void ITrayView.Failed(string message) =>
        MessageBox.Show(Loc.Format("MonitoringStopped", message), Loc.Get("Brand"),
            MessageBoxButton.OK, MessageBoxImage.Error);

    private void CreateMenu()
    {
        if (_tray == null || _tray.ContextMenuStrip != null) return;
        var menu = new Forms.ContextMenuStrip();
        _openMenuItem = new Forms.ToolStripMenuItem(Loc.Get("TrayOpen"), null,
            (_, _) => Dispatcher.Invoke(OpenMain));
        menu.Items.Add(_openMenuItem);
        _pauseMenuItem = new Forms.ToolStripMenuItem(Loc.Get("PauseMonitoring"), null,
            (_, _) => Dispatcher.Invoke(ToggleMonitoring));
        menu.Items.Add(_pauseMenuItem);
        _settingsMenuItem = new Forms.ToolStripMenuItem(Loc.Get("TraySettings"), null,
            (_, _) => Dispatcher.Invoke(OpenSettings));
        menu.Items.Add(_settingsMenuItem);
        _exitMenuItem = new Forms.ToolStripMenuItem(Loc.Get("TrayExit"), null,
            (_, _) => Dispatcher.Invoke(ExitApplication));
        menu.Items.Add(_exitMenuItem);

        _tray.ContextMenuStrip = menu;
    }

    private void InitializeTray()
    {
        using (var iconResource = System.Windows.Application.GetResourceStream(
                   new Uri("pack://application:,,,/Assets/ExitEcho.ico")).Stream)
        {
            _trayIconStream = new MemoryStream();
            iconResource.CopyTo(_trayIconStream);
            _trayIconStream.Position = 0;
            var iconSize = Forms.SystemInformation.SmallIconSize;
            _trayIcon = new System.Drawing.Icon(_trayIconStream, iconSize.Width, iconSize.Height);
        }

        _tray = new Forms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = Loc.Get("Brand"),
            Visible = true
        };
        _trayClickTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(Forms.SystemInformation.DoubleClickTime + 50)
        };
        _trayClickTimer.Tick += (_, _) =>
        {
            _trayClickTimer.Stop();
            OpenMain();
        };
        _tray.MouseClick += OnTrayMouseClick;
        _tray.MouseDoubleClick += OnTrayMouseDoubleClick;
    }

    private void OnTrayMouseClick(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button != Forms.MouseButtons.Left)
            return;

        var now = Environment.TickCount64;
        if (_lastTrayDoubleClickAt >= 0 &&
            now - _lastTrayDoubleClickAt < Forms.SystemInformation.DoubleClickTime)
            return;
        _trayClickTimer?.Start();
    }

    private void OnTrayMouseDoubleClick(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button != Forms.MouseButtons.Left)
            return;

        _trayClickTimer?.Stop();
        _lastTrayDoubleClickAt = Environment.TickCount64;
        OpenMain();
    }

    private void EnsureVisuals()
    {
        ++_idleGeneration;
        if (_visualsReady || !_ownsInstanceMutex) return;
        // Avoid allocating an emulated D3D surface on the basic Windows renderer.
        if (MotionPreferences.SoftwareAdapter)
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Resources/Design.xaml") });
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Resources/Icons.xaml") });
        Loc.SetLanguage(_settings.Language);
        MotionPreferences.Current.SetMode(_settings.Motion);
        ApplyTheme();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        _visualsReady = true;
    }

    private (Rect Bounds, WindowState State)? _lastPlacement;

    // Tray-only startup needs the monitor, but no visual tree.
    private void EnsureWorkspace()
    {
        if (!_ownsInstanceMutex || _exiting || _main != null) return;
        EnsureVisuals();
        _main = new MainWindow(this);
        if (_lastPlacement is { } saved && !saved.Bounds.IsEmpty)
        {
            _main.WindowStartupLocation = WindowStartupLocation.Manual;
            _main.Left = saved.Bounds.Left;
            _main.Top = saved.Bounds.Top;
            _main.Width = saved.Bounds.Width;
            _main.Height = saved.Bounds.Height;
            _main.WindowState = saved.State;
        }
        _main.Closing += (_, _) =>
        {
            // RestoreBounds becomes empty once the native window has been destroyed.
            if (_main is not { } window || _exiting) return;
            _lastPlacement = (window.RestoreBounds, window.WindowState == WindowState.Maximized
                ? WindowState.Maximized : WindowState.Normal);
        };
        _main.Closed += WorkspaceClosed;
        if (_host.Native && !_startupPagesReleased) _main.ContentRendered += OnDashboardPainted;
        MainWindow = _main;
        _main.StateChanged += (_, _) => StartSampling();
    }

    private void WorkspaceClosed(object? sender, EventArgs e)
    {
        if (!ReferenceEquals(sender, _main) || _exiting) return;
        _main = null;
        MainWindow = null;
        ScheduleReclaim();
    }

    private bool _startupPagesReleased;

    private async void OnDashboardPainted(object? sender, EventArgs e)
    {
        if (sender is not MainWindow dashboard) return;
        dashboard.ContentRendered -= OnDashboardPainted;
        // DirectComposition runs independently after upload. Reclaim startup
        // pages once, never during WPF frame callbacks or a scene transition.
        await Task.Delay(2400);
        while (_main == dashboard && !_exiting)
        {
            long remaining = 1200 - (Environment.TickCount64 - dashboard.LastInteraction);
            if (remaining <= 0) break;
            await Task.Delay((int)remaining);
        }
        await Dispatcher.InvokeAsync(() =>
        {
            if (_startupPagesReleased || _main != dashboard || _exiting || _playing ||
                !dashboard.IsVisible || dashboard.WindowState == WindowState.Minimized ||
                dashboard.Signal.BusyRendering || _automatic != null || _sampling ||
                _notifications.Count != 0 || Windows.Count != 1 ||
                System.Windows.Input.Mouse.Captured != null ||
                Environment.TickCount64 - dashboard.LastInteraction < 1200)
                return;
            _startupPagesReleased = true;
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            _ = K32EmptyWorkingSet(-1);
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private int _idleGeneration;
    private bool _startupTrimPending = true;

    private void ScheduleTrayIdle()
    {
        if (_ownsInstanceMutex && !_exiting && _main == null && (_host.Native || _visualsReady || _startupTrimPending))
            ScheduleReclaim();
    }

    private bool TrayIdle(int generation) =>
        generation == _idleGeneration && !_exiting && _main == null &&
        Windows.Count == 0 && _automatic == null && _notifications.Count == 0;

    // Only trim on the transition to idle, never on a recurring timer.
    // The monitor stays live. Windows may page code back in on subsequent use.
    [DllImport("kernel32.dll")]
    private static extern bool K32EmptyWorkingSet(nint process);

    private async void ScheduleReclaim()
    {
        int generation = ++_idleGeneration;
        bool hadVisuals = _visualsReady;
        await Task.Delay(1800);
        if (!TrayIdle(generation)) return;
        if (_host.Native && !_sampling && _pendingNotifications.Count == 0)
        {
            RequestNativeIdle();
            return;
        }
        if (hadVisuals)
        {
            AppIconCache.Clear();
            SignalArt.ReleaseTextures();
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);

            // Keep fast reopenings warm. Startup has no visual resources to retain.
            await Task.Delay(8200);
            if (!TrayIdle(generation) || !_visualsReady || _playing || _sampling) return;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _visualsReady = false;
            Resources = new ResourceDictionary();
        }
        else if (!_startupTrimPending || _playing || _sampling) return;

        // If a window opened first, its close path takes over.
        _startupTrimPending = false;
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        // GetCurrentProcess pseudo-handle, valid only for this process.
        _ = K32EmptyWorkingSet(-1);

        // Startup only: the first monitor scans and runtime warm-up touch more
        // code pages. Give those back once, only if still idle after warm-up.
        if (hadVisuals) return;
        await Task.Delay(13000);
        if (TrayIdle(generation) && !_visualsReady && !_playing && !_sampling &&
            _pendingNotifications.Count == 0)
            _ = K32EmptyWorkingSet(-1);
    }

    internal void OpenMain()
    {
        EnsureWorkspace();
        if (_main is null)
            return;
        if (!_main.IsVisible)
            _main.Show();
        var handle = new WindowInteropHelper(_main).Handle;
        if (IsIconic(handle))
            ShowWindow(handle, 9); // SW_RESTORE
        else if (_main.WindowState == WindowState.Minimized)
            _main.WindowState = WindowState.Normal;
        if (!_main.IsActive)
            _main.Activate();
        SetForegroundWindow(handle);
        _main.Focus();
        if (_settings.CheckUpdates) CheckReleases();
    }

    internal void OpenSettings() => PresentSettings(false);

    private void PresentSettings(bool gaming)
    {
        EnsureWorkspace();
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(this);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }
        if (_main != null)
        {
            _settingsWindow.GeneralPage.Visibility = gaming ? Visibility.Collapsed : Visibility.Visible;
            _settingsWindow.GamingPage.Visibility = gaming ? Visibility.Visible : Visibility.Collapsed;
            _main.ShowPage(_settingsWindow, gaming ? _main.GameShortcut : _main.SettingsNav);
            OpenMain();
            return;
        }
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    internal void OpenIgnoredApps()
    {
        OpenMain();
        _main?.ShowIgnoredApps();
    }

    internal void SetLanguage(string language)
    {
        _settings.Language = language;
        SaveSettings();
        Loc.SetLanguage(language);
    }

    internal void SetTheme(string theme)
    {
        _settings.Theme = ThemePalettes.IsSupported(theme) ? theme : "system";
        SaveSettings();
        ApplyTheme();
    }

    internal bool SetStartup(bool enabled)
    {
        try
        {
            SettingsStore.SetStartup(enabled);
            _settings.StartWithWindows = enabled;
            SaveSettings();
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            MessageBox.Show(Loc.Format("StartupFailed", exception.Message), Loc.Get("Brand"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        return SettingsStore.IsStartupEnabled();
    }

    internal void SetNotifications(bool enabled)
    {
        if (!enabled) CancelAutomatic();
        _settings.ShowNotifications = enabled;
        if (!enabled)
            _pendingNotifications.Clear();
        SaveSettings();
    }

    internal void SetNotificationDelay(int seconds)
    {
        _settings.NotificationDelaySeconds = Math.Clamp(seconds, 3, 60);
        if (_activeMonitor is not null)
            _activeMonitor.NotificationDelaySeconds = _settings.NotificationDelaySeconds;
        SaveSettings();
    }

    internal void SetMotion(string mode)
    {
        MotionPreferences.Current.SetMode(mode);
        _settings.Motion = MotionPreferences.Current.Mode;
        SaveSettings();
    }

    private void SaveSettings()
    {
        try { SettingsStore.Save(_settings); if (_host.Native) NativeChannel.Send("U"); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(Loc.Format("SettingsSaveFailed", exception.Message), Loc.Get("Brand"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    internal void ToggleMonitoring() => _host.ToggleMonitoring();

    internal void RemoveIgnored(IgnoredRule? rule)
    {
        if (rule is null || !_ignoredItems.Remove(rule))
            return;
        if (!rule.IsProcess)
            _ignored.Remove(rule.AppName);
        if (!SaveIgnored())
        {
            if (!rule.IsProcess)
                _ignored.Add(rule.AppName);
            _ignoredItems.Add(rule);
        }
    }

    internal void Ignore(string name, LeftoverEvent? source = null)
    {
        CancelAutomatic();
        if (_ignored.Add(name))
        {
            var rule = new IgnoredRule(name);
            _ignoredItems.Add(rule);
            if (!SaveIgnored())
            {
                _ignored.Remove(name);
                _ignoredItems.Remove(rule);
                return;
            }
        }
        if (source is not null)
            MarkHistoryIgnored(source);
        foreach (var window in _notifications.Where(window =>
                     string.Equals(window.AppName, name, StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            MarkHistoryIgnored(window.CurrentLeftover);
            window.Close();
        }
        foreach (var pending in _pendingNotifications.Where(item =>
                     string.Equals(item.AppName, name, StringComparison.OrdinalIgnoreCase)))
            MarkHistoryIgnored(pending);
        _pendingNotifications.RemoveAll(item => string.Equals(item.AppName, name, StringComparison.OrdinalIgnoreCase));
    }

    internal void IgnoreProcess(LeftoverEvent leftover, LeftoverProcess process)
    {
        CancelAutomatic();
        var rule = new IgnoredRule(leftover.AppName, leftover.ExecutablePath, process.Name);
        if (!_ignoredItems.Any(item => item.IsProcess &&
            string.Equals(item.AppName, rule.AppName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(item.ExecutablePath, rule.ExecutablePath, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(item.ProcessName, rule.ProcessName, StringComparison.OrdinalIgnoreCase)))
        {
            if (rule.ExecutablePath is null &&
                MessageBox.Show(Loc.Format("IgnoreProcessWithoutPathWarning", rule.AppName, rule.ProcessName!),
                    Loc.Get("Brand"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            _ignoredItems.Add(rule);
            if (!SaveIgnored())
            {
                _ignoredItems.Remove(rule);
                return;
            }
        }
        foreach (var notification in _notifications.ToArray())
        {
            if (IgnoreStore.Filter(notification.CurrentLeftover, _ignoredItems) is null)
                MarkHistoryIgnored(notification.CurrentLeftover);
            notification.ApplyIgnoredRules(_ignoredItems);
        }
        foreach (var details in Windows.OfType<DetailsWindow>().ToArray())
            details.ApplyIgnoredRules(_ignoredItems);
        if (IgnoreStore.Filter(leftover, _ignoredItems) is null)
            MarkHistoryIgnored(leftover);
    }

    private void MarkHistoryIgnored(LeftoverEvent leftover)
    {
        if (_historyIds.TryGetValue(leftover, out var historyId))
            _history.MarkIgnored(historyId.Value);
    }

    internal void OpenDetails(LeftoverEvent leftover, Window? origin = null)
    {
        EnsureVisuals();
        var details = new DetailsWindow(leftover, origin);
        details.Closed += (_, _) => ScheduleTrayIdle();
        details.LeftoversEnded += ended =>
        {
            if (ended.Count > 0 && _historyIds.TryGetValue(leftover, out var id))
                _history.MarkEnded(id.Value, ended);
        };
        details.Show();
    }

    internal void TransferHistoryId(LeftoverEvent previous, LeftoverEvent current)
    {
        if (_historyIds.TryGetValue(previous, out var id))
            _historyIds.Add(current, new StrongBox<Guid>(id.Value));
    }

    internal void OpenHistory()
    {
        EnsureWorkspace();
        if (_historyWindow is null)
        {
            _historyWindow = new HistoryWindow(_history.Entries);
            _historyWindow.Closed += (_, _) => _historyWindow = null;
        }
        if (_main != null)
        {
            _main.ShowPage(_historyWindow, _main.HistoryNav);
            OpenMain();
            return;
        }
        _historyWindow.Show();
        _historyWindow.Activate();
    }

    internal void NotificationClosed(NotificationWindow window)
    {
        _notifications.Remove(window);
        ShowPendingNotifications();
        PositionNotifications();
        if (_notifications.Count == 0 && _pendingNotifications.Count == 0)
        {
            _notificationScreenName = null;
            if (_main == null && !_exiting && _ownsInstanceMutex) ScheduleReclaim();
        }
    }

    void ITrayView.MonitoringChanged()
    {
        if (_paused)
        {
            StopSampling();
            _playing = false;
            _pendingNotifications.Clear();
            ScheduleTrayIdle();
        }
        else StartSampling();
        _analytics?.UpdateCharts();
        UpdateMonitoringState();
    }

    private void UpdateMonitoringState()
    {
        UpdateMenuLocalization();
        _main?.UpdateStatus();
    }

    private void UpdateMenuLocalization()
    {
        if (_openMenuItem is not null) _openMenuItem.Text = Loc.Get("TrayOpen");
        if (_pauseMenuItem is not null)
            _pauseMenuItem.Text = Loc.Get(_paused ? "ResumeMonitoring" : "PauseMonitoring");
        if (_settingsMenuItem is not null) _settingsMenuItem.Text = Loc.Get("TraySettings");
        if (_exitMenuItem is not null) _exitMenuItem.Text = Loc.Get("TrayExit");
    }

    private void ShowLeftover(LeftoverEvent leftover) => Present(leftover, RecordDetection(leftover));

    private Guid RecordDetection(LeftoverEvent leftover)
    {
        var id = _history.Record(leftover);
        if (!_ignored.Contains(leftover.AppName) && IgnoreStore.Filter(leftover, _ignoredItems) is { } visible)
            Track(id, visible);
        return id;
    }

    private void Present(LeftoverEvent leftover, Guid historyId)
    {
        var filtered = IgnoreStore.Filter(leftover, _ignoredItems);
        if (filtered is null)
        {
            _history.MarkIgnored(historyId);
            return;
        }
        leftover = filtered;
        _historyIds.Add(leftover, new StrongBox<Guid>(historyId));
        _eventCount++;
        _main?.UpdateStatus();
        if (_ignored.Contains(leftover.AppName) || !_settings.ShowNotifications)
        {
            if (_ignored.Contains(leftover.AppName))
                _history.MarkIgnored(historyId);
            return;
        }

        if (_playing && !leftover.Game) return;
        var key = NotificationKey(leftover);
        var existing = _notifications.FirstOrDefault(window => !window.IsClosing &&
            string.Equals(window.IdentityKey, key, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            existing.UpdateLeftover(leftover);
            return;
        }
        var pendingIndex = _pendingNotifications.FindIndex(item =>
            string.Equals(NotificationKey(item), key, StringComparison.OrdinalIgnoreCase));
        if (pendingIndex >= 0)
        {
            _pendingNotifications[pendingIndex] = leftover;
            return;
        }
        _pendingNotifications.Add(leftover);
        ShowPendingNotifications();
    }

    internal static string NotificationKey(LeftoverEvent leftover) =>
        string.IsNullOrWhiteSpace(leftover.ExecutablePath)
            ? "name:" + leftover.AppName.Trim()
            : "path:" + leftover.ExecutablePath.Trim().Replace('/', '\\');

    private void ShowPendingNotifications()
    {
        if (_playing || _exiting || _pendingNotifications.Count == 0) return;
        if (_notificationScreenName is null)
            _notificationScreenName = Forms.Screen.FromPoint(Forms.Control.MousePosition).DeviceName;
        while (_pendingNotifications.Count > 0 && _notifications.Count < NotificationCapacity())
        {
            var next = _pendingNotifications[0];
            _pendingNotifications.RemoveAt(0);
            if (next.Reopened.IsCancellationRequested) continue;
            if (!_settings.ShowNotifications || _ignored.Contains(next.AppName))
            {
                if (_ignored.Contains(next.AppName))
                    MarkHistoryIgnored(next);
                continue;
            }
            var filtered = IgnoreStore.Filter(next, _ignoredItems);
            if (filtered is null)
            {
                MarkHistoryIgnored(next);
                continue;
            }
            if (!ReferenceEquals(filtered, next))
                TransferHistoryId(next, filtered);
            EnsureVisuals();
            var window = new NotificationWindow(this, filtered);
            _notifications.Add(window);
            window.SourceInitialized += (_, _) => PositionNotifications();
            window.Show();
        }
    }

    private Forms.Screen NotificationScreen() => Forms.Screen.AllScreens.FirstOrDefault(screen =>
        string.Equals(screen.DeviceName, _notificationScreenName, StringComparison.OrdinalIgnoreCase))
        ?? Forms.Screen.FromPoint(Forms.Control.MousePosition);

    private int NotificationCapacity()
    {
        var screen = NotificationScreen();
        var scale = _notifications.Count == 0 ? 1d :
            PresentationSource.FromVisual(_notifications[0])?.CompositionTarget?.TransformFromDevice.M22 ?? 1d;
        var height = _notifications.Count == 0 ? 200d : _notifications[0].Height;
        return Math.Clamp((int)Math.Floor((screen.WorkingArea.Height * scale - 8) / (height + 8)), 0, 3);
    }

    private void PositionNotifications()
    {
        if (_notifications.Count == 0)
            return;
        var screen = NotificationScreen();
        for (var index = 0; index < _notifications.Count; index++)
        {
            var window = _notifications[index];
            var transform = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var topLeft = transform.Transform(new System.Windows.Point(screen.WorkingArea.Left, screen.WorkingArea.Top));
            var bottomRight = transform.Transform(new System.Windows.Point(screen.WorkingArea.Right, screen.WorkingArea.Bottom));
            var left = Math.Clamp(bottomRight.X - window.Width - 16, topLeft.X,
                Math.Max(topLeft.X, bottomRight.X - window.Width));
            var top = Math.Clamp(bottomRight.Y - (index + 1) * (window.Height + 8), topLeft.Y,
                Math.Max(topLeft.Y, bottomRight.Y - window.Height));
            if (!MotionPreferences.Current.Enabled || !window.IsLoaded)
            {
                window.Left = left;
                window.Top = top;
                continue;
            }
            AnimatePosition(window, Window.LeftProperty, left);
            AnimatePosition(window, Window.TopProperty, top);
        }
    }

    private static void AnimatePosition(Window window, DependencyProperty property, double target)
    {
        var current = (double)window.GetValue(property);
        if (double.IsNaN(current) || Math.Abs(current - target) < 0.5)
            return;
        window.BeginAnimation(property, null);
        window.SetValue(property, target);
        window.BeginAnimation(property, new DoubleAnimation(current, target, TimeSpan.FromMilliseconds(MotionTiming.LayoutMs))
        { FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private void ExitApplication()
    {
        _exiting = true;
        _monitorCancellation?.Cancel();
        _pendingNotifications.Clear();
        foreach (var window in _notifications.ToArray())
            window.Close();
        _main?.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        StopSampling();
        Loc.LanguageChanged -= UpdateMenuLocalization;
        if (_visualsReady) SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _trayClickTimer?.Stop();
        _monitorCancellation?.Cancel();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.ContextMenuStrip?.Dispose();
            _tray.Dispose();
        }
        _trayIcon?.Dispose();
        _trayIconStream?.Dispose();
        if (_standalone) _host.Dispose();
        base.OnExit(e);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) =>
        Dispatcher.BeginInvoke(new Action(() => { if (_visualsReady) ApplyTheme(); }));

    private void ApplyTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        var systemLight = key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
        _lightTheme = _settings.Theme == "light" || (_settings.Theme == "system" && systemLight);
        var palette = ThemePalettes.Resolve(_settings.Theme, systemLight);
        foreach (var (name, hex) in palette.Brushes())
            Resources[name] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        var notificationTop = (Color)ColorConverter.ConvertFromString(palette.NotificationTop)!;
        var notificationBottom = (Color)ColorConverter.ConvertFromString(palette.NotificationBottom)!;
        Resources["NotificationBackgroundBrush"] = notificationTop == notificationBottom
            ? new SolidColorBrush(notificationTop)
            : new LinearGradientBrush(notificationTop, notificationBottom, 90);
        foreach (Window window in Windows)
            ApplyWindowTheme(window);
    }

    private static string IgnoredFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExitEcho", "ignored.json");

    private static string LegacyIgnoredFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CloseTrace", "ignored.json");

    private bool SaveIgnored()
    {
        if (_ignoredLoadError is not null)
        {
            MessageBox.Show(Loc.Format("IgnoredLoadFailed", _ignoredLoadError), Loc.Get("Brand"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false; // Keep an unreadable existing file intact.
        }
        try
        {
            IgnoreStore.Save(IgnoredFile, _ignoredItems);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(Loc.Format("IgnoredSaveFailed", exception.Message), Loc.Get("Brand"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int valueSize);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr window, int command);
}
