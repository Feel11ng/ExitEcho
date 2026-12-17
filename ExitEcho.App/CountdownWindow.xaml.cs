using System.IO;
using System.Diagnostics;
using System.Windows;
using ExitEcho.App.Localization;
using ExitEcho.Core;

namespace ExitEcho.App;

public partial class CountdownWindow : Window
{
    internal CountdownWindow(App app, LeftoverEvent item, IEnumerable<PassiveMonitor.AutoAttempt> attempts)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => app.ApplyWindowTheme(this);
        Targets.Text = item.AppName + "  →  " + string.Join(", ", attempts.Select(t => t.Target.Name));
        SizeChanged += (_, _) =>
        {
            Left = SystemParameters.WorkArea.Right - ActualWidth - 16;
            Top = SystemParameters.WorkArea.Bottom - ActualHeight - 16;
        };
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    internal async Task<bool> WaitAsync(CancellationTokenSource cancel)
    {
        Closed += Cancel;
        try
        {
            var painted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ContentRendered += (_, _) => painted.TrySetResult();
            Remaining.Text = PassiveMonitor.AutoAttempt.Seconds + " " + Loc.Get("Seconds");
            Show();
            await painted.Task.WaitAsync(TimeSpan.FromSeconds(3), cancel.Token);
            bool CanContinue() => !cancel.IsCancellationRequested && IsVisible &&
                WindowState != WindowState.Minimized && PassiveMonitor.AutoAttempt.DesktopAvailable();
            var timer = Stopwatch.StartNew();
            for (int i = PassiveMonitor.AutoAttempt.Seconds; i > 0; i--)
            {
                TimeLeft.ScaleX = (double)i / PassiveMonitor.AutoAttempt.Seconds;
                Remaining.Text = i + " " + Loc.Get("Seconds");
                if (!CanContinue() || timer.Elapsed.TotalSeconds > PassiveMonitor.AutoAttempt.Seconds + 2) return false;
                await Task.Delay(1000, cancel.Token);
            }
            return CanContinue() && timer.Elapsed.TotalSeconds <= PassiveMonitor.AutoAttempt.Seconds + 2;
        }
        catch (TimeoutException) { return false; }
        catch (OperationCanceledException) { return false; }
        finally
        {
            Closed -= Cancel;
            if (IsLoaded) Close();
        }
        void Cancel(object? sender, EventArgs e) => cancel.Cancel();
    }
}

public partial class App
{
    private RuleStore? _automation;
    internal RuleStore Automation => _automation ??= new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExitEcho", "automation.json"));
    private CancellationTokenSource? _automatic;
    internal void CancelAutomatic() => _automatic?.Cancel();

    // All rule access and state transitions occur on the dispatcher.
    // Overlapping groups go to manual review instead of stacking timers.
    private async void Review(LeftoverEvent item)
    {
        var generation = _monitorGeneration;
        var filtered = IgnoreStore.Filter(item, _ignoredItems);
        if (_paused || _exiting) return;
        if (_playing || _automatic != null || _ignoredLoadError != null || filtered == null ||
            !_settings.ShowNotifications || _ignored.Contains(item.AppName) ||
            _monitorCancellation == null || !Automation.Rules.Any(r => r.Enabled))
        {
            ShowLeftover(item);
            return;
        }

        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(
            _monitorCancellation.Token, item.Reopened);
        var attempts = filtered.Processes.Select(p => RuleKey.For(item, p) is { } key &&
            Automation.Enabled(key) ? PassiveMonitor.AutoAttempt.Begin(item, p, key, cancel.Token) : null)
            .OfType<PassiveMonitor.AutoAttempt>().ToArray();
        if (attempts.Length == 0) { ShowLeftover(item); return; }

        var historyId = RecordDetection(item);
        _automatic = cancel;
        var ended = new List<LeftoverProcess>();
        try
        {
            EnsureVisuals();
            var countdown = new CountdownWindow(this, item, attempts);
            if (await countdown.WaitAsync(cancel))
            {
                foreach (var attempt in attempts)
                {
                    if (cancel.IsCancellationRequested || _paused || _playing || _exiting || !_settings.ShowNotifications ||
                        _ignored.Contains(item.AppName) || RuleKey.For(item, attempt.Target) is not { } key ||
                        !Automation.Enabled(key) || IgnoreStore.Filter(item, _ignoredItems)?.Processes.Contains(attempt.Target) != true)
                        break;
                    var bytes = PassiveMonitor.CurrentMemory(attempt.Target) ?? attempt.Target.WorkingSetBytes;
                    if (await Task.Run(attempt.Execute))
                        ended.Add(attempt.Target with { WorkingSetBytes = bytes });
                }
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        { System.Diagnostics.Debug.WriteLine(ex.Message); }
        finally { _automatic = null; ScheduleTrayIdle(); }

        if (ended.Count != 0)
        {
            _history.MarkEnded(historyId, ended, true);
            if (ended.Count == item.Processes.Count) _eventCount++;
            _main?.UpdateStatus();
        }
        if (_paused || _exiting || generation != _monitorGeneration || item.Reopened.IsCancellationRequested) return;
        var remaining = item.Processes.ExceptBy(ended.Select(p => p.Pid), p => p.Pid).ToArray();
        if (remaining.Length > 0) Present(item with { Processes = remaining }, historyId);
    }
}
