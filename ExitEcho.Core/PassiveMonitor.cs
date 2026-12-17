using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;

namespace ExitEcho.Core;

public sealed record LeftoverProcess(string Name, int Pid, long StartUtcTicks, long WorkingSetBytes)
{
    public string? ImagePath { get; init; }
    public bool IsRoot { get; init; }
    public bool SharedLauncher { get; init; }
    public bool LauncherHelper => SharedLauncher && GameOptions.Assistant(Name);
    public string? ParentName { get; init; }
    internal nint PreviousWindow { get; init; }
}
public sealed record LeftoverEvent(string AppName, IReadOnlyList<LeftoverProcess> Processes,
    string? ExecutablePath = null)
{
    public CancellationToken Reopened { get; init; }
    public bool RootRunning { get; init; }
    public bool Game { get; init; }
    public bool ActiveIo { get; init; }
}

public sealed partial class PassiveMonitor
{
    public event Action<LeftoverEvent>? LeftoversFound;
    public bool WriteToConsole { get; set; } = true;
    private int _notificationDelaySeconds = 8;
    public int NotificationDelaySeconds
    {
        get => Volatile.Read(ref _notificationDelaySeconds);
        set => Volatile.Write(ref _notificationDelaySeconds, Math.Clamp(value, 3, 60));
    }

    private readonly record struct ProcessId(int Pid, long StartUtcTicks);
    private readonly record struct StartEvent(ProcessId Id, int ParentPid, string Name);
    private readonly record struct StopEvent(int Pid, long UtcTicks);

    private sealed class ProcessRecord(StartEvent start)
    {
        public StartEvent Start { get; set; } = start;
        public long? StoppedUtcTicks { get; set; }
    }

    private sealed class AppSession(ProcessId root, string name, string? executablePath)
    {
        public ProcessId Root { get; } = root;
        public GameOptions? Options { get; set; }
        public bool Game { get; set; }
        public ProcessId? Launcher { get; set; }
        public long NextLookup { get; set; }
        public string Name { get; } = name;
        public string? ExecutablePath { get; } = executablePath;
        public HashSet<ProcessId> Related { get; } = [root];
        public Dictionary<ProcessId, nint> Windows { get; } = [];
        public Dictionary<ProcessId, ulong> Bytes { get; } = [];
        public DateTimeOffset? LastWindowGone { get; set; }
        public CancellationTokenSource? Pending { get; set; }
        public DateTimeOffset? CompletedAt { get; set; }
    }

    private static readonly HashSet<string> SystemNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "ApplicationFrameHost", "ShellExperienceHost", "StartMenuExperienceHost",
        "SearchHost", "SearchApp", "RuntimeBroker", "TextInputHost", "LockApp",
        "dwm", "csrss", "winlogon", "services", "svchost", "conhost", "smss",
        "System", "Registry", "fontdrvhost", "WmiPrvSE", "sihost", "taskhostw",
        "lsass", "wininit", "spoolsv", "audiodg", "dllhost", "sppsvc", "ctfmon", "taskmgr", "MsMpEng", "SystemSettings", "SecurityHealthSystray"
    };

    // The desktop test controller is tooling, not an application being watched.
    private static readonly HashSet<string> TestInfrastructureNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "codex-computer-use"
    };

    private readonly ConcurrentQueue<StartEvent> _starts = new();
    private readonly ConcurrentQueue<StopEvent> _stops = new();
    private readonly Dictionary<ProcessId, ProcessRecord> _known = new();
    private readonly Dictionary<int, List<long>> _stopHistory = [];
    private readonly List<AppSession> _sessions = [];
    private readonly HashSet<ProcessId> _seenRoots = [];
    private readonly HashSet<ProcessId> _internalProcesses = [];
    private HashSet<ProcessId> _observed = [];
    private HashSet<ProcessId> _incoming = [];

    private static ProcessId Identity(int pid, long startUtcTicks) =>
        new(pid, startUtcTicks - startUtcTicks % TimeSpan.TicksPerMillisecond);

    public async Task WatchAsync(CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("ExitEcho requires Windows.");

        var selfPid = Environment.ProcessId;
        // The pseudo-handle targets this process, without a managed Process snapshot.
        if (!GetProcessTimes(-1, out var createdAt, out _, out _, out _))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        var selfId = Identity(selfPid, DateTime.FromFileTimeUtc(createdAt).Ticks);
        _internalProcesses.Add(selfId);
        var selfName = System.IO.Path.GetFileNameWithoutExtension(Environment.ProcessPath) ?? "ExitEcho";
        _known.TryAdd(selfId, new ProcessRecord(new StartEvent(selfId, 0, selfName)));

        using var startWatcher = new ManagementEventWatcher(new WqlEventQuery("SELECT * FROM Win32_ProcessStartTrace"));
        using var stopWatcher = new ManagementEventWatcher(new WqlEventQuery("SELECT * FROM Win32_ProcessStopTrace"));
        startWatcher.EventArrived += OnStarted;
        stopWatcher.EventArrived += OnStopped;

        var usePolling = false;
        try
        {
            startWatcher.Start();
            stopWatcher.Start();
        }
        catch (Exception exception) when (exception is ManagementException or UnauthorizedAccessException or COMException)
        {
            startWatcher.Stop();
            stopWatcher.Stop();
            usePolling = true;
        }

        try
        {
            // Seed both paths so pre-existing window owners and their helpers
            // have the same parent information regardless of WMI permissions.
            PollProcessSnapshot();
            var nextPoll = Environment.TickCount64 + 600;
            // Each scan clears both maps. Never share them with the independent
            // final checks performed by the monitor or automation.
            var scan = new WindowScan();
            WindowScan? finalScan = null;
            var sessions = new List<AppSession>();
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (usePolling && Environment.TickCount64 >= nextPoll)
                {
                    PollProcessSnapshot();
                    nextPoll = Environment.TickCount64 + 600;
                }
                DrainEvents();

                var windows = scan.Read();
                var rootsChanged = false;
                foreach (var (id, _) in windows)
                {
                    if (id.Pid == selfPid || _seenRoots.Contains(id))
                        continue;
                    if (_internalProcesses.Contains(id)) continue;
                    if (IsDescendantOf(id, _internalProcesses))
                    {
                        _internalProcesses.Add(id);
                        continue;
                    }
                    if (!TryGetLiveProcess(id, out var name, out _, out var imagePath, readMemory: false) || name is null)
                        continue;
                    if (TestInfrastructureNames.Contains(name))
                    {
                        _internalProcesses.Add(id);
                        continue;
                    }
                    if (SystemNames.Contains(name))
                    {
                        _seenRoots.Add(id);
                        continue;
                    }

                    var app = new AppSession(id, name, imagePath);
                    _sessions.Add(app);
                    _seenRoots.Add(id);
                    _known.TryAdd(id, new ProcessRecord(new StartEvent(id, 0, name)));
                    rootsChanged = true;
                }

                // Separate apps launched from IDEs, shells and launchers. An independent
                // visible process owns its own subtree, regardless of enumeration order.
                if (rootsChanged)
                {
                    foreach (var session in _sessions)
                    {
                        session.Related.Clear();
                        session.Related.Add(session.Root);
                    }
                    ResolveDescendants();
                }

                UpdateGames(windows);
                // DrainEvents may remove sessions during this loop.
                sessions.Clear();
                sessions.AddRange(_sessions);
                foreach (var app in sessions)
                {
                    // Tray apps can reopen without starting a new process.
                    bool visible = false;
                    foreach (var id in app.Related)
                    {
                        if (!windows.TryGetValue(id, out var hwnd)) continue;
                        app.Windows[id] = hwnd;
                        visible = true;
                    }
                    if (visible)
                    {
                        app.Pending?.Cancel();
                        app.Pending?.Dispose();
                        app.Pending = null;
                        app.LastWindowGone = app.CompletedAt = null;
                        app.Bytes.Clear();
                        continue;
                    }
                    if (app.CompletedAt is not null)
                    {
                        if (DateTimeOffset.UtcNow - app.CompletedAt >= TimeSpan.FromSeconds(30)
                            && !HasLiveMember(app.Related))
                            _sessions.Remove(app);
                        continue;
                    }

                    if (app.LastWindowGone is null)
                    {
                        app.LastWindowGone = DateTimeOffset.UtcNow;
                        foreach (var id in app.Related)
                            if (ReadBytes(id) is ulong bytes) app.Bytes[id] = bytes;
                    }
                    if (DateTimeOffset.UtcNow - app.LastWindowGone < TimeSpan.FromSeconds(NotificationDelaySeconds))
                        continue;

                    if (usePolling && Environment.TickCount64 >= nextPoll)
                    {
                        PollProcessSnapshot();
                        nextPoll = Environment.TickCount64 + 600;
                    }
                    DrainEvents();
                    if (!_sessions.Contains(app))
                        continue;
                    var currentWindows = (finalScan ??= new WindowScan()).Read();
                    if (app.Related.Any(currentWindows.ContainsKey))
                    {
                        app.LastWindowGone = null;
                        continue;
                    }
                    var busy = app.Bytes.Any(pair => ReadBytes(pair.Key) is ulong now &&
                        now > pair.Value && now - pair.Value >= 1024 * 1024);
                    if (busy && DateTimeOffset.UtcNow - app.LastWindowGone < TimeSpan.FromSeconds(NotificationDelaySeconds + 5))
                        continue;
                    PrintSurvivors(app, busy);
                    app.CompletedAt = DateTimeOffset.UtcNow;
                }

                PruneHistory();
                await Task.Delay(_sessions.Any(a => a.LastWindowGone != null && a.CompletedAt == null) ? 200 : 350, cancellationToken);
            }
        }
        finally
        {
            startWatcher.Stop();
            stopWatcher.Stop();
        }
    }

    private void OnStarted(object sender, EventArrivedEventArgs args)
    {
        try
        {
            var data = args.NewEvent;
            var pid = Convert.ToInt32(data["ProcessID"]);
            var eventTicks = DateTime.FromFileTimeUtc(Convert.ToInt64(data["TIME_CREATED"])).Ticks;
            var actualTicks = TryGetStartTicks(pid);
            var startTicks = actualTicks is not null && actualTicks <= eventTicks + TimeSpan.TicksPerMillisecond
                ? actualTicks.Value : eventTicks;
            _starts.Enqueue(new StartEvent(Identity(pid, startTicks),
                Convert.ToInt32(data["ParentProcessID"]), Convert.ToString(data["ProcessName"]) ?? "unknown"));
        }
        catch (Exception exception) when (exception is ManagementException or InvalidOperationException or ArgumentException or Win32Exception)
        {
        }
    }

    private void OnStopped(object sender, EventArrivedEventArgs args)
    {
        try
        {
            var data = args.NewEvent;
            _stops.Enqueue(new StopEvent(Convert.ToInt32(data["ProcessID"]),
                DateTime.FromFileTimeUtc(Convert.ToInt64(data["TIME_CREATED"])).Ticks));
        }
        catch (Exception exception) when (exception is ManagementException or InvalidOperationException or ArgumentException)
        {
        }
    }

    private void PollProcessSnapshot()
    {
        _incoming.Clear();
        ReadSnapshot();

        foreach (var old in _observed)
            if (!_incoming.Contains(old))
                _stops.Enqueue(new StopEvent(old.Pid, DateTime.UtcNow.Ticks));
        (_observed, _incoming) = (_incoming, _observed);
    }

    private void DrainEvents()
    {
        if (_starts.IsEmpty && _stops.IsEmpty) return;
        while (_starts.TryDequeue(out var started))
        {
            if (TestInfrastructureNames.Contains(Path.GetFileNameWithoutExtension(started.Name)))
                _internalProcesses.Add(started.Id);
            if (_known.TryGetValue(started.Id, out var existing))
            {
                if (existing.Start.ParentPid == 0 && started.ParentPid != 0)
                    existing.Start = started;
            }
            else
                _known.Add(started.Id, new ProcessRecord(started));
        }
        while (_stops.TryDequeue(out var stopped))
        {
            if (!_stopHistory.TryGetValue(stopped.Pid, out var times))
                _stopHistory[stopped.Pid] = times = [];
            times.Add(stopped.UtcTicks);
        }

        foreach (var (id, record) in _known)
            if (record.StoppedUtcTicks is null && _stopHistory.TryGetValue(id.Pid, out var times))
                foreach (var time in times)
                    if (time >= id.StartUtcTicks && (record.StoppedUtcTicks is null || time < record.StoppedUtcTicks))
                        record.StoppedUtcTicks = time;

        ResolveInternalDescendants();
        _sessions.RemoveAll(app => _internalProcesses.Contains(app.Root));
        ResolveDescendants();
    }

    private void ResolveInternalDescendants()
    {
        bool changed;
        do
        {
            changed = false;
            foreach (var child in _known.Values)
            {
                if (_internalProcesses.Contains(child.Start.Id))
                    continue;
                if (HasParentIn(child.Start, _internalProcesses))
                    changed |= _internalProcesses.Add(child.Start.Id);
            }
        } while (changed);
    }

    private bool IsDescendantOf(ProcessId id, HashSet<ProcessId> ancestors)
    {
        var visited = new HashSet<ProcessId>();
        for (var depth = 0; depth < 32 && visited.Add(id); depth++)
        {
            if (ancestors.Contains(id))
                return true;
            if (!_known.TryGetValue(id, out var record) || record.Start.ParentPid == 0)
            {
                using var searcher = new ManagementObjectSearcher(
                    $"SELECT ParentProcessId, CreationDate, Name FROM Win32_Process WHERE ProcessId = {id.Pid}");
                using var results = searcher.Get();
                var process = results.Cast<ManagementObject>().FirstOrDefault();
                if (process is null)
                    return false;
                using (process)
                {
                    if (process["CreationDate"] is not string creationDate ||
                        Identity(id.Pid, ManagementDateTimeConverter.ToDateTime(creationDate).ToUniversalTime().Ticks) != id)
                        return false;
                    var started = new StartEvent(id, Convert.ToInt32(process["ParentProcessId"]),
                        Convert.ToString(process["Name"]) ?? "unknown");
                    if (record is null)
                        _known.Add(id, new ProcessRecord(started));
                    else
                        record.Start = started;
                    record = _known[id];
                }
            }
            if (HasParentIn(record.Start, ancestors))
                return true;
            var parent = FindParent(id, record.Start.ParentPid);
            if (parent is null)
            {
                var parentTicks = TryGetStartTicks(record.Start.ParentPid);
                if (parentTicks is null)
                    return false;
                id = Identity(record.Start.ParentPid, parentTicks.Value);
            }
            else
                id = parent.Start.Id;
        }
        return false;
    }

    private ProcessRecord? FindParent(ProcessId id, int parentPid)
    {
        ProcessRecord? parent = null;
        foreach (var item in _known.Values)
        {
            var candidate = item.Start.Id;
            if (candidate.Pid == parentPid && candidate.StartUtcTicks <= id.StartUtcTicks &&
                (item.StoppedUtcTicks is null || item.StoppedUtcTicks >= id.StartUtcTicks) &&
                (parent == null || candidate.StartUtcTicks > parent.Start.Id.StartUtcTicks))
                parent = item;
        }
        return parent;
    }

    private bool HasParentIn(StartEvent child, HashSet<ProcessId> ancestors)
    {
        foreach (var id in ancestors)
        {
            if (id.Pid != child.ParentPid || id.StartUtcTicks > child.Id.StartUtcTicks) continue;
            if (!_known.TryGetValue(id, out var parent) || parent.StoppedUtcTicks is null ||
                parent.StoppedUtcTicks >= child.Id.StartUtcTicks) return true;
        }
        return false;
    }

    private void ResolveDescendants()
    {
        bool changed;
        do
        {
            changed = false;
            foreach (var child in _known.Values)
            {
                if (_seenRoots.Contains(child.Start.Id) || _internalProcesses.Contains(child.Start.Id) ||
                    SystemNames.Contains(Path.GetFileNameWithoutExtension(child.Start.Name))) continue;
                foreach (var app in _sessions)
                {
                    if (app.Related.Contains(child.Start.Id))
                        continue;
                    if (HasParentIn(child.Start, app.Related))
                        changed |= app.Related.Add(child.Start.Id);
                }
            }
        } while (changed);
    }

    private readonly HashSet<ProcessId> _relatedAtPrune = [];
    private long _nextPrune;
    private void PruneHistory()
    {
        if (Environment.TickCount64 < _nextPrune) return;
        _nextPrune = Environment.TickCount64 + 5000;
        var oldest = DateTime.UtcNow.AddSeconds(-60).Ticks;
        var related = _relatedAtPrune;
        related.Clear();
        foreach (var app in _sessions)
        {
            related.UnionWith(app.Related);
            if (app.Launcher is {} launcher) related.Add(launcher);
        }
        // Dictionary.Remove is safe during enumeration on .NET 10. Only
        // recheck a launcher if it would otherwise be evicted this pass.
        var games = Games.Enabled;
        foreach (var (id, record) in _known)
        {
            if (id.StartUtcTicks >= oldest || related.Contains(id)) continue;
            if (games && record.StoppedUtcTicks == null)
            {
                var stem = Stem(record.Start.Name);
                if ((GameOptions.Launcher(stem) || GameOptions.Assistant(stem)) && NativeIdentity(id.Pid) == id)
                {
                    related.Add(id);
                    continue;
                }
            }
            _known.Remove(id);
        }
        foreach (var (pid, times) in _stopHistory)
        {
            times.RemoveAll(time => time < oldest);
            if (times.Count == 0) _stopHistory.Remove(pid);
        }
        _seenRoots.RemoveWhere(id => !related.Contains(id) && id.StartUtcTicks < oldest && NativeIdentity(id.Pid) != id);
        _internalProcesses.RemoveWhere(id => id.StartUtcTicks < oldest && NativeIdentity(id.Pid) != id);
    }

    private void PrintSurvivors(AppSession app, bool busy, Dictionary<ProcessId,string>? parents = null)
    {
        var survivors = new List<LeftoverProcess>();
        foreach (var id in app.Related)
        {
            if (!_internalProcesses.Contains(id) && TryGetLiveProcess(id, out var name, out var ram, out var imagePath) && name != null && !SystemNames.Contains(name))
                survivors.Add(new LeftoverProcess(name, id.Pid, id.StartUtcTicks, ram)
                    {
                        PreviousWindow = app.Windows.GetValueOrDefault(id),
                        ImagePath = imagePath,
                        IsRoot = id == app.Root,
                        ParentName = parents?.GetValueOrDefault(id) ?? ParentOf(id),
                        SharedLauncher = Games.Enabled && (GameOptions.Launcher(name) || GameOptions.Assistant(name))
                    });
        }
        IncludeLauncher(app, survivors);
        if (survivors.Count == 0)
            return;

        app.Pending = new CancellationTokenSource();
        LeftoversFound?.Invoke(new LeftoverEvent(app.Name, survivors, app.ExecutablePath)
        {
            Game = app.Game,
            Reopened = app.Pending.Token,
            RootRunning = survivors.Any(p => p.Pid == app.Root.Pid && p.StartUtcTicks == app.Root.StartUtcTicks),
            ActiveIo = busy
        });
        if (!WriteToConsole)
            return;

        Console.WriteLine($"{app.Name} left {survivors.Count} processes running");
        foreach (var item in survivors.OrderBy(item => item.Pid))
            Console.WriteLine($"{item.Name} | {item.Pid} | {item.WorkingSetBytes / 1024.0 / 1024.0:F1} MiB");
    }

    private static long? TryGetStartTicks(int pid)
    {
        var handle = OpenProcess(Query, false, pid);
        if (handle == 0) return null;
        try
        {
            return GetProcessTimes(handle, out var created, out _, out _, out _)
                ? DateTime.FromFileTimeUtc(created).Ticks : null;
        }
        finally { CloseHandle(handle); }
    }

    // One handle ties all readings to the same process, even if a PID is reused.
    // Window discovery only needs the image. Read RAM when preparing a report.
    private static bool TryGetLiveProcess(ProcessId id, out string? name, out long ram,
        out string? path, bool readMemory = true)
    {
        name = path = null;
        ram = 0;
        var handle = OpenProcess(Query | Synchronize, false, id.Pid);
        if (handle != 0)
        {
            try
            {
                if (WaitForSingleObject(handle, 0) != 258 ||
                    !GetProcessTimes(handle, out var created, out _, out _, out _) ||
                    Math.Abs(DateTime.FromFileTimeUtc(created).Ticks - id.StartUtcTicks) > TimeSpan.TicksPerMillisecond)
                    return false;
                path = ReadImagePath(handle);
                if (path != null)
                {
                    name = Stem(Path.GetFileName(path));
                    if (!readMemory) return true;
                    if (K32GetProcessMemoryInfo(handle, out var info, (uint)Marshal.SizeOf<Memory>()))
                    {
                        ram = (long)info.WorkingSet;
                        return true;
                    }
                }
            }
            finally { CloseHandle(handle); }
        }

        // Preserve the managed fallback for processes with restricted access.
        try
        {
            using var process = Process.GetProcessById(id.Pid);
            if (process.HasExited || Math.Abs(process.StartTime.ToUniversalTime().Ticks - id.StartUtcTicks) > TimeSpan.TicksPerMillisecond)
                return false;
            name = process.ProcessName;
            if (readMemory) ram = process.WorkingSet64;
            path ??= TryGetExecutablePath(id);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    private static string? TryGetExecutablePath(ProcessId id)
    {
        var handle = OpenProcess(Query, false, id.Pid);
        if (handle == 0) return null;
        try
        {
            return GetProcessTimes(handle, out var created, out _, out _, out _) &&
                Math.Abs(DateTime.FromFileTimeUtc(created).Ticks - id.StartUtcTicks) <= TimeSpan.TicksPerMillisecond
                ? ReadImagePath(handle) : null;
        }
        finally { CloseHandle(handle); }
    }

    private static string? ReadImagePath(nint handle)
    {
        // Only grow for long executable paths (ERROR_INSUFFICIENT_BUFFER).
        foreach (var size in (ReadOnlySpan<int>)[512, 32768])
        {
            var buffer = System.Buffers.ArrayPool<char>.Shared.Rent(size);
            try
            {
                var length = size;
                if (QueryFullProcessImageNameW(handle, 0, buffer, ref length))
                    return new string(buffer, 0, length);
                if (Marshal.GetLastWin32Error() != 122) break;
            }
            finally { System.Buffers.ArrayPool<char>.Shared.Return(buffer); }
        }
        return null;
    }

    private static Dictionary<ProcessId, nint> VisibleWindows() => new WindowScan().Read();

    private sealed class WindowScan
    {
        private readonly Dictionary<ProcessId, nint> _windows = new();
        private readonly Dictionary<int, ProcessId?> _identities = new();
        private readonly EnumWindowsCallback _visit;

        public WindowScan() => _visit = Visit;

        public Dictionary<ProcessId, nint> Read()
        {
            _windows.Clear();
            _identities.Clear();
            if (!EnumWindows(_visit, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return _windows;
        }

        private bool Visit(nint window, nint parameter)
        {
            // Shell cloaking includes windows on other virtual desktops.
            if (!IsWindowVisible(window)) return true;
            GetWindowThreadProcessId(window, out var rawPid);
            var pid = unchecked((int)rawPid);
            if (!_identities.TryGetValue(pid, out var id))
            {
                id = NativeIdentity(pid);
                _identities.Add(pid, id);
            }
            if (id is not null) _windows.TryAdd(id.Value, window);
            return true;
        }
    }

    private delegate bool EnumWindowsCallback(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(IntPtr process, out long creationTime, out long exitTime,
        out long kernelTime, out long userTime);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, [Out] char[] executablePath,
        ref int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
