using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Runtime.InteropServices;
using ExitEcho.Core;

namespace ExitEcho.App;

internal sealed record AppRank(string Name, string? Path, int Events, int Closed, long Memory, Guid Latest);
internal sealed record Summary(int Events, int Closed, int Automatic, long Memory, AppRank[] Ranking)
{
    internal static Summary From(IEnumerable<HistoryEntry> history, DateTimeOffset since)
    {
        var entries = history.Where(e => e.DetectedAt >= since).OrderByDescending(e => e.DetectedAt).ToArray();
        var rows = entries.GroupBy(e => e.ExecutablePath ?? e.AppName, StringComparer.OrdinalIgnoreCase)
            .Select(g => new AppRank(g.First().AppName, g.First().ExecutablePath, g.Count(),
                g.Sum(e => e.EndedCount), g.Sum(e => e.EndedBytes), g.First().Id))
            .OrderByDescending(r => r.Events).ThenByDescending(r => r.Memory).ThenBy(r => r.Name).ToArray();
        return new(entries.Length, entries.Sum(e => e.EndedCount), entries.Sum(e => e.AutoCount),
            entries.Sum(e => e.EndedBytes), rows);
    }
}

public partial class App
{
    private sealed class Capture(LeftoverEvent source)
    {
        public LeftoverEvent Source { get; } = source;
        public List<UsagePoint> Points { get; } = [];
        public long Started { get; } = Environment.TickCount64;
    }

    private readonly Dictionary<Guid, Capture> _captures = [];
    private readonly List<UsagePoint> _machine = [];
    private AnalyticsWindow? _analytics;
    private bool _sampling;
    private int _epoch;
    internal IReadOnlyList<UsagePoint> Machine => _machine;
    internal bool IsTracking(Guid id) => _captures.ContainsKey(id);

    internal IReadOnlyList<UsagePoint> ReadPoints(Guid id)
    {
        if (_captures.TryGetValue(id, out var capture)) return capture.Points;
        try
        {
            var path = HistoryStore.MetricsPath(id);
            if (File.Exists(path) && new FileInfo(path).Length < 100000)
                return (JsonSerializer.Deserialize<List<UsagePoint>>(File.ReadAllText(path)) ?? [])
                    .Where(p => p != null).TakeLast(31).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { Debug.WriteLine(ex.Message); }
        return [];
    }

    internal void OpenMetrics(LeftoverEvent item)
    {
        if (!_historyIds.TryGetValue(item, out var id)) { OpenAnalytics(); return; }
        if (!_captures.ContainsKey(id.Value) && !item.Reopened.IsCancellationRequested &&
            !_ignored.Contains(item.AppName) && _history.Entries.Any(e => e.Id == id.Value) &&
            IgnoreStore.Filter(item, _ignoredItems) is { } filtered)
            Track(id.Value, filtered);
        OpenAnalytics(id.Value);
    }

    internal void OpenAnalytics(Guid? id = null)
    {
        EnsureWorkspace();
        if (_analytics == null)
        {
            _analytics = new AnalyticsWindow(this);
            _analytics.Closed += (_, _) => { _analytics = null; _machine.Clear(); };
        }
        if (_main != null)
        {
            _main.ShowPage(_analytics, _main.AnalyticsNav);
            OpenMain();
        }
        else
        {
            _analytics.Show();
            if (_analytics.WindowState == System.Windows.WindowState.Minimized)
                _analytics.WindowState = System.Windows.WindowState.Normal;
            _analytics.Activate();
        }
        _analytics.SelectEvent(id);
        StartSampling();
    }

    private void Track(Guid id, LeftoverEvent group)
    {
        if (_paused || _exiting) return;
        _captures[id] = new(group);
        StartSampling();
    }

    private void Finish(Guid id)
    {
        if (!_captures.Remove(id, out var capture) || capture.Points.Count == 0 ||
            !_history.Entries.Any(e => e.Id == id)) return;
        try
        {
            var path = HistoryStore.MetricsPath(id);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(capture.Points));
            File.Move(path + ".tmp", path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Debug.WriteLine(ex.Message); }
    }

    private void StopSampling()
    {
        _epoch++;
        foreach (var id in _captures.Keys.ToArray()) Finish(id);
        _machine.Clear();
    }

    private bool ChartsVisible => _analytics != null &&
        (_main ?? (System.Windows.Window)_analytics) is { IsVisible: true, WindowState: not System.Windows.WindowState.Minimized };
    private bool HasWork => !_exiting && !_paused && (ChartsVisible || _captures.Count > 0);

    private async void StartSampling()
    {
        if (_sampling || !HasWork) return;
        _sampling = true;
        var epoch = _epoch;
        try
        {
            using var meter = await Task.Run(() => new ResourceMeter());
            while (HasWork && epoch == _epoch)
            {
                var batch = new Dictionary<Guid,IReadOnlyList<LeftoverProcess>>();
                foreach (var (id, capture) in _captures.ToArray())
                {
                    var app = capture.Source;
                    if (app.Reopened.IsCancellationRequested || _ignored.Contains(app.AppName) ||
                        !_history.Entries.Any(e => e.Id == id) || IgnoreStore.Filter(app, _ignoredItems) is not {} filtered ||
                        (Environment.TickCount64 - capture.Started > 61000 && (!ChartsVisible || _analytics?.Selected != id)))
                        Finish(id);
                    else batch[id] = filtered.Processes;
                }
                if (!HasWork) break;
                var includeMachine = ChartsVisible;
                var snapshot = await Task.Run(() => meter.Sample(batch, includeMachine));
                if (epoch != _epoch || _exiting) break;
                if (includeMachine && ChartsVisible)
                {
                    _machine.Add(snapshot.Machine);
                    if (_machine.Count > 31) _machine.RemoveAt(0);
                }
                foreach (var id in batch.Keys)
                {
                    if (!_captures.TryGetValue(id, out var capture)) continue;
                    if (capture.Source.Reopened.IsCancellationRequested || !snapshot.Groups.TryGetValue(id, out var point))
                    { Finish(id); continue; }
                    capture.Points.Add(point);
                    if (capture.Points.Count > 31) capture.Points.RemoveAt(0);
                }
                if (ChartsVisible) _analytics?.UpdateCharts();
                if (HasWork) await Task.Delay(2000);
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ExternalException)
        { Debug.WriteLine(ex.Message); await Task.Delay(2000); }
        finally
        {
            _sampling = false;
            if (HasWork) StartSampling();
            else ScheduleTrayIdle();
        }
    }
}
