using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ExitEcho.Core;

namespace ExitEcho.App;

// The portable host starts the view through inherited pipes. Direct managed
// builds and machines without a compatible snapshot API use the standalone path.
internal static class TrayEntry
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args is ["--native", var parent])
        {
            NativeChannel.Run(parent);
            return;
        }
        if (NativeChannel.Packaged && args is not ["--standalone"])
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(NativeChannel.Launcher) { UseShellExecute = false });
            return;
        }
        using var activate = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ExitEcho.Gui.Activate");
        using var mutex = new Mutex(true, @"Local\ExitEcho.Gui", out var first);
        if (!first) { activate.Set(); return; }
        try
        {
            using var host = new TrayHost();
            var registration = ThreadPool.RegisterWaitForSingleObject(activate,
                (_, _) => host.Post(host.OpenMain), null, Timeout.Infinite, false);
            try { host.Run(); }
            finally { registration.Unregister(null); }
        }
        finally { mutex.ReleaseMutex(); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void RunView(TrayHost host, bool native = false)
    {
        var app = new App(host) { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        if (native) host.ConnectNative();
        app.Run();
    }
}

internal interface ITrayView
{
    void Post(Action action);
    void ShowDashboard(bool settings);
    void MonitoringChanged();
    void PlayingChanged(bool playing);
    void Found(LeftoverEvent item);
    void Failed(string message);
    void Quit();
}

internal sealed class TrayHost : IDisposable
{
    private readonly Queue<Action> _inbox = new();
    private ShellTray? _shell;
    private ITrayView? _view;
    private Action<ITrayView>? _pending;
    private volatile bool _exiting;
    private bool _trimPending = true;
    private readonly Task<AppSettings>? _loading;
    private AppSettings? _settings;
    internal TrayHost(Task<AppSettings>? loading = null) => _loading = loading;
    internal AppSettings Settings => _settings ??= _loading == null
        ? SettingsStore.Load() : _loading.GetAwaiter().GetResult();
    internal PassiveMonitor? Monitor { get; private set; }
    internal CancellationTokenSource? Cancellation { get; private set; }
    internal int Generation { get; private set; }
    internal bool IsPaused { get; private set; }
    internal bool Playing { get; private set; }
    internal bool NeedsFallback => _shell == null && !Native;
    internal bool Native { get; private set; }

    internal void ConnectNative()
    {
        Native = true;
        Start();
    }

    internal void SetPaused(bool value)
    {
        if (value == IsPaused) return;
        if (value) Pause(); else Start();
        _view?.MonitoringChanged();
    }

    internal void Run()
    {
        // Match WPF's system DPI awareness before creating the first HWND.
        SetProcessDPIAware();
        _shell = new ShellTray(this, Exit);
        if (!_shell.Start())
        {
            _shell.Dispose();
            _shell = null;
        }
        Start();
        if (_shell != null)
        {
            TrimStartup();
            while (!_exiting && _pending == null)
            {
                Drain();
                if (_exiting || _pending != null) break;
                int result = GetMessage(out var message, 0, 0, 0);
                if (result == 0) return;
                if (result < 0) break;
                TranslateMessage(in message);
                DispatchMessage(in message);
            }
        }
        if (!_exiting) TrayEntry.RunView(this);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X, Y;
        public uint Private;
    }
    [DllImport("user32")] private static extern bool SetProcessDPIAware();
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetMessage(out Message msg, nint hwnd, uint min, uint max);
    [DllImport("user32")] private static extern bool TranslateMessage(in Message msg);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint DispatchMessage(in Message msg);

    // Keep callbacks on the owner thread. Never run application code inside
    // the shell window procedure. Handover and enqueue share the same lock.
    internal void Post(Action action)
    {
        lock (_inbox)
        {
            if (_exiting) return;
            if (_view != null) { _view.Post(action); return; }
            _inbox.Enqueue(action);
            _shell?.Wake();
        }
    }

    private void Drain()
    {
        while (!_exiting && _pending == null)
        {
            Action action;
            lock (_inbox)
            {
                if (_inbox.Count == 0) return;
                action = _inbox.Dequeue();
            }
            action();
        }
    }

    internal void Attach(ITrayView view)
    {
        lock (_inbox)
        {
            _view = view;
            while (_inbox.TryDequeue(out var action)) view.Post(action);
        }
        var pending = _pending;
        _pending = null;
        pending?.Invoke(view);
    }

    private void Deliver(Action<ITrayView> action)
    {
        if (_exiting) return;
        if (_view != null) action(_view);
        else
        {
            _pending += action;
        }
    }

    internal void OpenMain() => Deliver(v => v.ShowDashboard(false));
    internal void OpenSettings() => Deliver(v => v.ShowDashboard(true));

    private void Exit()
    {
        _exiting = true;
        _view?.Quit();
    }

    internal void ToggleMonitoring()
    {
        SetPaused(!IsPaused);
        if (Native) NativeChannel.Send(IsPaused ? "P" : "R");
    }

    private void Pause()
    {
        ++Generation;
        IsPaused = true;
        Playing = false;
        Monitor = null;
        Cancellation?.Cancel();
    }

    private void Start()
    {
        IsPaused = false;
        var generation = ++Generation;
        var monitor = Monitor = new PassiveMonitor
        {
            Games = new GameOptions(Settings.GameMode, Settings.GamePaths),
            WriteToConsole = false,
            NotificationDelaySeconds = Settings.NotificationDelaySeconds
        };
        Cancellation?.Dispose();
        var cancellation = Cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        bool Current() => !_exiting && generation == Generation;
        monitor.PlayingChanged += playing => Post(() =>
        {
            if (!Current()) return;
            Playing = playing && Settings.GameMode;
            _view?.PlayingChanged(Playing);
            if (!Playing && _trimPending && _view == null) TrimStartup();
        });
        if (Native)
        {
            monitor.LeftoversFound += item => { if (Current()) _view?.Found(item); };
            return;
        }
        monitor.LeftoversFound += item => Post(() =>
        {
            if (Current()) Deliver(v => { if (Current()) v.Found(item); });
        });
        _ = Task.Run(async () =>
        {
            try { await monitor.WatchAsync(token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                Post(() =>
                {
                    if (!Current()) return;
                    Pause();
                    _view?.MonitoringChanged();
                    Deliver(v => v.Failed(error.Message));
                });
            }
        });
    }

    [DllImport("kernel32.dll")]
    private static extern bool K32EmptyWorkingSet(nint process);

    private async void TrimStartup()
    {
        await Task.Delay(1800).ConfigureAwait(false);
        Post(Reclaim);
    }

    private async void Reclaim()
    {
        if (!_trimPending || _exiting || Playing || _view != null || _pending != null) return;
        _trimPending = false;
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        _ = K32EmptyWorkingSet(-1);
        await Task.Delay(13000).ConfigureAwait(false);
        Post(() =>
        {
            if (!_exiting && !Playing && _view == null && _pending == null)
                _ = K32EmptyWorkingSet(-1);
        });
    }

    public void Dispose()
    {
        lock (_inbox) { _exiting = true; _view = null; }
        Pause();
        Cancellation?.Dispose();
        _shell?.Dispose();
    }
}
