using System.Windows;
using System.Windows.Controls;
using ExitEcho.Core;
using ExitEcho.App.Localization;
using Button = System.Windows.Controls.Button;

namespace ExitEcho.App;

public partial class App
{
    private bool _playing;
    internal void OpenGameSettings()
    {
        PresentSettings(true);
        _settingsWindow?.GameToggle.BringIntoView();
        _settingsWindow?.GameToggle.Focus();
    }

    internal bool Playing => _playing;

    internal void UpdateGames(bool enabled, string[] paths)
    {
        _settings.GameMode = enabled;
        _settings.GamePaths = paths;
        if (_activeMonitor != null) _activeMonitor.Games = new(enabled, paths);
        if (!enabled) SetPlaying(false);
        else if (_host.Native) RefreshGames();
        _main?.UpdateStatus();
        SaveSettings();
    }

    private void SetPlaying(bool playing)
    {
        if (_playing == playing) return;
        _playing = playing;
        _main?.UpdateStatus();
        if (playing)
        {
            CancelAutomatic();
            _pendingNotifications.RemoveAll(n => !n.Game);
            foreach (var window in _notifications.ToArray()) window.Close();
            return;
        }

        // Do not surface stale reports after a second game has closed.
        foreach (var old in _pendingNotifications.ToArray())
        {
            var current = old.Processes.Where(p => PassiveMonitor.CurrentMemory(p) != null).ToArray();
            if (current.Length == old.Processes.Count) continue;
            var index = _pendingNotifications.IndexOf(old);
            if (current.Length == 0) _pendingNotifications.RemoveAt(index);
            else
            {
                var next = old with { Processes = current };
                TransferHistoryId(old, next);
                _pendingNotifications[index] = next;
            }
        }
        ShowPendingNotifications();
        ScheduleTrayIdle();
    }
}

public partial class SettingsWindow
{
    private void OnGameToggle(object sender, RoutedEventArgs e)
    {
        if (!_loading) _app.UpdateGames(GameToggle.IsChecked == true, _app.Settings.GamePaths);
        UpdateList();
    }

    private void OnAddGame(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.Get("AddGame"), Filter = "EXE (*.exe)|*.exe", Multiselect = true, CheckFileExists = true
        };
        if (dialog.ShowDialog(Window.GetWindow(GameToggle) ?? this) != true) return;
        var paths = _app.Settings.GamePaths.Concat(dialog.FileNames.Where(p =>
            p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        _app.UpdateGames(true, paths);
        UpdateList();
    }

    private void UpdateList()
    {
        RefreshGameState();
        GameOptionsPanel.Visibility = GameToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        Games.ItemsSource = _app.Settings.GamePaths;
    }

    internal void RefreshGameState()
    {
        GameStateLabel.Text = Localization.Loc.Get(!_app.Settings.GameMode ? "DisabledGame"
            : _app.IsPaused ? "Paused" : _app.Playing ? "SceneGaming" : "WaitingGame");
    }

    private void OnRemoveGame(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: string path })
        {
            _app.UpdateGames(_app.Settings.GameMode, _app.Settings.GamePaths.Where(p => p != path).ToArray());
            UpdateList();
        }
    }
}
