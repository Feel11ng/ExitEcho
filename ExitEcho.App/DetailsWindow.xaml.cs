using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ExitEcho.Core;
using ExitEcho.App.Localization;

namespace ExitEcho.App;

public partial class DetailsWindow : Window
{
    private readonly LeftoverEvent _leftover;
    private IReadOnlyList<LeftoverProcess> _visibleProcesses;
    private int _animatedCards;
    private bool _removingProcess;
    internal event Action<IReadOnlyList<LeftoverProcess>>? LeftoversEnded;

    public DetailsWindow(LeftoverEvent leftover, Window? origin = null)
    {
        InitializeComponent();
        if (origin is not null)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = origin.Left + origin.Width - Width;
            Top = origin.Top + origin.Height - Height;
        }
        SourceInitialized += (_, _) => ((App)System.Windows.Application.Current).ApplyWindowTheme(this);
        _leftover = leftover;
        _visibleProcesses = leftover.Processes;
        AppTitle.Text = leftover.AppName;
        var appIcon = AppIconCache.Get(leftover.ExecutablePath);
        if (appIcon is not null)
        {
            AppIcon.Source = appIcon;
            AppIcon.Visibility = Visibility.Visible;
            AppIconFallback.Visibility = Visibility.Collapsed;
        }
        RefreshLocalization();
        Loc.LanguageChanged += RefreshLocalization;
        Closed += (_, _) => Loc.LanguageChanged -= RefreshLocalization;
        Loaded += (_, _) => AnimateOpen();
    }

    private void RefreshLocalization()
    {
        ActivityText.Text = _visibleProcesses.Any(p => p.SharedLauncher) ? Loc.Get("LauncherHint") :
            _leftover.ActiveIo ? Loc.Get("ActiveIo") :
            _leftover.RootRunning ? Loc.Get("RootRunning") : "";
        ActivityText.Visibility = ActivityText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        SummaryText.Text = Loc.Format(Loc.PluralKey("DetailsSummary", _visibleProcesses.Count), _visibleProcesses.Count);
        MemorySummaryText.Text = Loc.Format("MemorySummary", Math.Ceiling(
            _visibleProcesses.Sum(process => process.WorkingSetBytes) / 1_000_000d));
        ProcessesList.ItemsSource = _visibleProcesses.Select(process => new
        {
            Process = process,
            Name = process.SharedLauncher ? process.Name + " · " +
                Loc.Get(process.LauncherHelper ? "LauncherHelper" : "Launcher") : process.Name,
            PidText = Loc.Format("PidValue", process.Pid),
            RamText = Loc.Format("RamValuePrecise", process.WorkingSetBytes / 1_000_000d)
        }).ToArray();
        EndLeftoversButton.IsEnabled = _visibleProcesses.Any(p => !p.SharedLauncher);
        RulesButton.Visibility = Choices(_visibleProcesses).Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void ApplyIgnoredRules(IEnumerable<IgnoredRule> rules)
    {
        var filtered = IgnoreStore.Filter(_leftover, rules);
        _visibleProcesses = filtered?.Processes ?? [];
        if (filtered is null)
            EventStepper.Status = LeftoverStatus.Ignored;
        _animatedCards = 0;
        RefreshLocalization();
    }

    private void OnInfo(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { CommandParameter: LeftoverProcess process })
            new ProcessInfoWindow(_leftover, process) { Owner = this }.ShowDialog();
    }

    private void OnIgnoreProcess(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: LeftoverProcess process })
        {
            if (_removingProcess) return;
            if (!MotionPreferences.Current.Enabled)
            {
                ((App)System.Windows.Application.Current).IgnoreProcess(_leftover, process);
                return;
            }
            var card = FindCard((DependencyObject)sender);
            if (card is null)
            {
                ((App)System.Windows.Application.Current).IgnoreProcess(_leftover, process);
                return;
            }
            _removingProcess = true;
            var height = card.ActualHeight;
            card.MinHeight = 0;
            card.Height = height;
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180));
            fade.Completed += (_, _) =>
            {
                ((App)System.Windows.Application.Current).IgnoreProcess(_leftover, process);
                _removingProcess = false;
            };
            card.BeginAnimation(OpacityProperty, fade);
            if (card.RenderTransform is TranslateTransform offset)
                offset.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(0, -3, TimeSpan.FromMilliseconds(180)));
            card.BeginAnimation(HeightProperty, new DoubleAnimation(height, 0, TimeSpan.FromMilliseconds(180)));
        }
    }

    private static Border? FindCard(DependencyObject child)
    {
        for (var current = VisualTreeHelper.GetParent(child); current is not null; current = VisualTreeHelper.GetParent(current))
            if (current is Border { Name: "ProcessCard" } card) return card;
        return null;
    }

    private void AnimateOpen()
    {
            if (!MotionPreferences.Current.Enabled)
            {
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
                HeaderOverline.Opacity = AppTitle.Opacity = SummaryGrid.Opacity = EchoMark.Opacity = 1;
                return;
            }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240))
            { EasingFunction = ease });
            var scale = new ScaleTransform(0.98, 0.98);
            DetailsBody.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
            DetailsBody.RenderTransform = scale;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(0.98, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(0.98, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });

            FadeIn(HeaderOverline, 55, 190);
            FadeIn(AppTitle, 95, 220);
            FadeIn(SummaryGrid, 135, 220);
            FadeIn(EchoMark, 205, 240);


    }

    private static void FadeIn(UIElement element, int delayMs, int durationMs)
    {
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(durationMs))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void OnProcessCardLoaded(object sender, RoutedEventArgs e)
    {
        var card = (Border)sender;
        if (!MotionPreferences.Current.Enabled)
        {
            card.Opacity = 1;
            card.RenderTransform = new TranslateTransform();
            return;
        }
        card.RenderTransform = new TranslateTransform(0, 4);
        var delay = TimeSpan.FromMilliseconds(40 + _animatedCards++ * 40);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(210))
        { BeginTime = delay, EasingFunction = ease });
        ((TranslateTransform)card.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(210)) { BeginTime = delay, EasingFunction = ease });
    }

    private RuleKey[] Choices(IEnumerable<LeftoverProcess> items) => items
        .Select(p => RuleKey.For(_leftover, p)).OfType<RuleKey>().Distinct().ToArray();

    private void OnAnalytics(object sender, RoutedEventArgs e) =>
        ((App)System.Windows.Application.Current).OpenMetrics(_leftover);

    private void OnRules(object sender, RoutedEventArgs e) =>
        new RulesWindow((App)System.Windows.Application.Current, this, Choices(_visibleProcesses)).ShowDialog();

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private async void OnEndLeftovers(object sender, RoutedEventArgs e)
    {
        var processes = _visibleProcesses.Where(p => !p.SharedLauncher).ToArray();
        if (processes.Length == 0)
            return;
        var confirmation = new ConfirmationWindow(_leftover.AppName, processes) { Owner = this };
        if (confirmation.ShowDialog() != true)
            return;
        // A modal dialog runs a nested message loop. Never add new targets after consent.
        processes = processes.Intersect(_visibleProcesses).ToArray();
        if (processes.Length == 0) return;
        IsEnabled = false;
        var completed = new List<LeftoverProcess>();
        foreach (var item in processes)
        {
            if (!IsVisible || !_visibleProcesses.Contains(item)) continue;
            var bytes = PassiveMonitor.CurrentMemory(item) ?? item.WorkingSetBytes;
            if (await Task.Run(() => PassiveMonitor.EndConfirmed(item)))
                completed.Add(item with { WorkingSetBytes = bytes });
        }

        var ended = completed.Count;
        if (ended > 0) LeftoversEnded?.Invoke(completed);
        if (ended == processes.Length)
        {
            EventStepper.Status = LeftoverStatus.Ended;
            EndLeftoversButton.IsEnabled = false;
            if (MotionPreferences.Current.Enabled)
                await Task.Delay(230);
        }

        if (!IsVisible) return;
        IsEnabled = true;
        var result = new CompletionWindow(ended, processes.Length) { Owner = this };
        result.ShowDialog();
        var app = (App)System.Windows.Application.Current;
        if (IsVisible && completed.Count != 0 && app.Automation.Error == null)
        {
            try
            {
                var suggestions = app.Automation.Manual(Choices(completed));
                if (suggestions.Count > 0)
                    new RulesWindow(app, this, suggestions.ToArray(), true).ShowDialog();
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            { System.Windows.MessageBox.Show(this, Loc.Format("SettingsSaveFailed", ex.Message)); }
        }
        Close();
    }
}
