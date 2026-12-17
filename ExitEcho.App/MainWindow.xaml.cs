using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ExitEcho.App.Localization;


namespace ExitEcho.App;

public partial class MainWindow : Window
{

    private static readonly DependencyProperty StatusTextProgressProperty = DependencyProperty.Register(
        nameof(StatusTextProgress), typeof(double), typeof(MainWindow),
        new PropertyMetadata(0d, (owner, _) => ((MainWindow)owner).UpdateStatusTextVisuals()));

    private double StatusTextProgress
    {
        get => (double)GetValue(StatusTextProgressProperty);
        set => SetValue(StatusTextProgressProperty, value);
    }

    private readonly App _app;
    internal long LastInteraction { get; private set; } = Environment.TickCount64;
    private bool? _lastPlaying;
    private bool? _lastPaused;
    private bool? _lastMaximized;
    private bool _ignoredExpanded;
    private int _lastEventCount = -1;
    private Guid? _recentEntryId;
    private int _recentTransition;
    private static bool MotionEnabled => MotionPreferences.Current.Enabled;

    public MainWindow(App app)
    {
        InitializeComponent();
        _app = app;
        RailSupport.MouseEnter += (_, _) => UpdateSupport(true);
        RailSupport.MouseLeave += (_, _) => UpdateSupport(RailSupport.IsKeyboardFocused);
        RailSupport.IsKeyboardFocusedChanged += (_, _) => UpdateSupport(RailSupport.IsMouseOver || RailSupport.IsKeyboardFocused);
        HomeNav.Tag = "active";
        RegisterNavigation();
        PreviewMouseMove += (_, _) => LastInteraction = Environment.TickCount64;
        PreviewMouseDown += (_, _) => LastInteraction = Environment.TickCount64;
        PreviewMouseWheel += (_, _) => LastInteraction = Environment.TickCount64;
        PreviewKeyDown += (_, _) => LastInteraction = Environment.TickCount64;
        SizeChanged += (_, _) => ResizeNavigation();
        MainContent.ScrollChanged += (_, e) =>
        {
            if (_ignoredExpanded && (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0))
                MainContent.ScrollToEnd();
        };
        IsVisibleChanged += (_, _) => { if (IsLoaded && IsVisible) RefreshWeek(); };
        Loc.LanguageChanged += OnLanguageChanged;
        MotionPreferences.Current.PropertyChanged += OnSystemParametersChanged;
        void IgnoredChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args) => UpdateIgnoredState();
        void HistoryChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args) => UpdateRecentActivity(true);
        Closed += (_, _) =>
        {
            app.IgnoredApps.CollectionChanged -= IgnoredChanged;
            app.HistoryEntries.CollectionChanged -= HistoryChanged;
            Loc.LanguageChanged -= OnLanguageChanged;
            MotionPreferences.Current.PropertyChanged -= OnSystemParametersChanged;
        };
        SourceInitialized += (_, _) => _app.ApplyWindowTheme(this);
        StateChanged += (_, _) => UpdateMainMaximizeIcon();
        IgnoredList.ItemsSource = app.IgnoredApps;
        app.IgnoredApps.CollectionChanged += IgnoredChanged;
        app.HistoryEntries.CollectionChanged += HistoryChanged;
        UpdateIgnoredState();
        UpdateRecentActivity();
        UpdateStatus();
        UpdateMainMaximizeIcon();
        Loaded += (_, _) =>
        {
            if (!MotionEnabled) return;
            EventCountText.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0.74, 1, TimeSpan.FromMilliseconds(400))
                { EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });

        };
    }

    internal void UpdateStatus()
    {
        if (_page is SettingsWindow settings) settings.RefreshGameState();
        var paused = _app.IsPaused;
        MonitoringText.Text = Loc.Get(_app.Playing ? "GameMode" : "MainMonitoring");
        PausedText.Text = Loc.Get("MainPaused");
        MonitoringSubtitle.Text = Loc.Get(_app.Playing ? "GameQuiet" : "MainWatchSubtitle");
        PausedSubtitle.Text = Loc.Get("MainPauseSubtitle");
        var ready = _app.Settings.GameMode && !paused;
        GameReadyDot.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;

        HeaderMonitoringText.Text = Loc.Get(_app.Playing ? "SceneGaming" : ready ? "SceneReady" : "Monitoring");
        HeaderPausedText.Text = Loc.Get("Paused");
        var eventCount = _app.EventCount;
        InteractionMotion.Count(EventCountText,eventCount);
        SessionCountLabel.Text = Loc.Get(Loc.PluralKey("MainSessionCount", eventCount));
        if (_lastEventCount >= 0 && eventCount > _lastEventCount && IsLoaded)
            AnimateNewLeftover();
        _lastEventCount = eventCount;
        PauseButtonText.Text = Loc.Get("PauseMonitoring");
        ResumeButtonText.Text = Loc.Get("ResumeMonitoring");
        PauseButton.SetValue(System.Windows.Automation.AutomationProperties.NameProperty,
            paused ? ResumeButtonText.Text : PauseButtonText.Text);

        var playing = _app.Playing && !paused;
        ResizeNavigation();
        if (_lastPaused == paused && _lastPlaying == playing) return;
        var animate = _lastPaused.HasValue && IsLoaded && MotionEnabled;
        Signal.Mode = paused ? "pause" : playing ? "game" : "watch";
        if (animate && !paused && _lastPaused == false)
        {
            foreach (var label in new[] { MonitoringText, MonitoringSubtitle, HeaderMonitoringText })
            {
                label.BeginAnimation(OpacityProperty,InteractionMotion.Move(.25,1,275));
            }
        }
        _lastPlaying = playing;
        _lastPaused = paused;
        Resources["SceneInk"] = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(
            paused ? "#FFD399" : playing ? "#FF99DA" : "#6FFFE0"));
        AnimateOpacity(GameScene, playing ? 1 : 0, 320, animate);
        AnimateOpacity(PauseScene, paused ? 1 : 0, 320, animate);
        AnimateStatusLayers(paused, animate);
    }

    private void AnimateStatusLayers(bool paused, bool animate)
    {
        AnimateStatusText(paused, animate);
        AnimateOpacity(paused ? PauseButtonContent : ResumeButtonContent, 0, 130, animate);
        AnimateOpacity(paused ? ResumeButtonContent : PauseButtonContent, 1, 130, animate, 70);
        PauseButtonContent.IsHitTestVisible = !paused;
        ResumeButtonContent.IsHitTestVisible = paused;
        AnimateScale(paused ? PauseIcon : PauseIncomingIcon, 0.88, 130, animate);
        AnimateScale(paused ? PauseIncomingIcon : PauseIcon, 1, 130, animate, 70);

        AnimateOpacity(PausedDot, paused ? 1 : 0, 200, animate);
        AnimateOpacity(MonitoringDot, paused ? 0 : 1, 200, animate);
    }

    private void AnimateStatusText(bool paused, bool animate)
    {
        var target = paused ? 1d : 0d;
        if (!animate)
        {
            BeginAnimation(StatusTextProgressProperty, null);
            StatusTextProgress = target;
            return;
        }

        // One live progress keeps all text layers synchronized when clicks interrupt a transition.
        BeginAnimation(StatusTextProgressProperty,
            new DoubleAnimation(StatusTextProgress, target, TimeSpan.FromMilliseconds(MotionTiming.StateMs))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private void UpdateStatusTextVisuals()
    {
        if (MonitoringText is null) return;
        var progress = Math.Clamp(StatusTextProgress, 0, 1);
        // The narrow crossover stays faint enough that both headings never read as full text.
        var monitoring = 1 - SmoothStep(0.05, 0.67, progress);
        var paused = SmoothStep(0.33, 0.95, progress);
        HeaderMonitoringText.Opacity = MonitoringText.Opacity = MonitoringSubtitle.Opacity = monitoring;
        HeaderPausedText.Opacity = PausedText.Opacity = PausedSubtitle.Opacity = paused;
        ((TranslateTransform)MonitoringText.RenderTransform).Y = -3 * progress;
        ((TranslateTransform)PausedText.RenderTransform).Y = 3 * (1 - progress);
        ((TranslateTransform)MonitoringSubtitle.RenderTransform).Y = -2 * progress;
        ((TranslateTransform)PausedSubtitle.RenderTransform).Y = 2 * (1 - progress);
    }

    private static double SmoothStep(double start, double end, double value)
    {
        var t = Math.Clamp((value - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static void AnimateOpacity(UIElement element, double target, int milliseconds, bool animate,
        int delayMilliseconds = 0)
    {
        var current = element.Opacity;
        element.BeginAnimation(OpacityProperty, null);
        element.Opacity = current;
        if (!animate) { element.Opacity = target; return; }
        if (current > 0.01 && target == 1) delayMilliseconds = 0;
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(current, target,
            TimeSpan.FromMilliseconds(milliseconds))
        { BeginTime = TimeSpan.FromMilliseconds(delayMilliseconds),
          EasingFunction = target == 0
              ? new SineEase { EasingMode = EasingMode.EaseInOut }
              : new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private static void AnimateScale(UIElement element, double target, int milliseconds, bool animate,
        int delayMilliseconds = 0)
    {
        if (element.RenderTransform is not ScaleTransform transform) return;
        foreach (var property in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            var current = (double)transform.GetValue(property);
            transform.BeginAnimation(property, null);
            transform.SetValue(property, current);
            if (!animate) { transform.SetValue(property, target); continue; }
            transform.BeginAnimation(property, new DoubleAnimation(current, target,
                TimeSpan.FromMilliseconds(milliseconds))
            { BeginTime = TimeSpan.FromMilliseconds(delayMilliseconds),
              EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
    }

    private void OnLanguageChanged()
    {
        UpdateStatus();
        UpdateRecentActivity();
        IgnoredList.Items.Refresh();
    }

    private void UpdateSupport(bool active)
    {
        void Fade(UIElement part, int ms)
        {
            double from = part.Opacity, to = active ? 1 : 0;
            part.Opacity = to;
            part.BeginAnimation(OpacityProperty, MotionEnabled && from != to
                ? new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
                  { FillBehavior = FillBehavior.Stop, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } }
                : null);
        }
        Fade(SupportFill, 180);
        Fade(SupportGlow, 240);
    }

    private void PulseSupport()
    {
        if (!MotionEnabled) return;
        var pulse = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        foreach (var (time, value) in new[] { (0, SupportScale.ScaleX), (65, .86), (160, 1.22), (330, 1.0) })
            pulse.KeyFrames.Add(new SplineDoubleKeyFrame(value, TimeSpan.FromMilliseconds(time), new KeySpline(.22,.6,.35,1)));
        pulse.Freeze();
        SupportScale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
        SupportScale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
    }

    private void OnRailSupport(object sender, RoutedEventArgs e)
    {
        PulseSupport();
        SettingsWindow.OpenSupportPage();
    }

    private void OnSystemParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MotionPreferences.Enabled)) return;
        UpdateSupport(RailSupport.IsMouseOver || RailSupport.IsKeyboardFocused);
        if (!MotionEnabled)
        {
            SupportScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            SupportScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        }
        _lastPaused = null;
        UpdateStatus();
    }

    private void UpdateRecentActivity(bool animate = false)
    {
        RefreshWeek();
        var latest = _app.HistoryEntries.FirstOrDefault();
        if (animate && IsLoaded && latest is not null && latest.Id != _recentEntryId && MotionEnabled)
        {
            var transition = ++_recentTransition;
            var fadeOut = new DoubleAnimation(RecentActivityRow.Opacity, 0, TimeSpan.FromMilliseconds(MotionTiming.FeedbackMs));
            fadeOut.Completed += (_, _) =>
            {
                if (transition != _recentTransition) return;
                SetRecentActivity(latest);
                RecentActivityRow.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                RecentActivityTranslate.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(180))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            };
            RecentActivityRow.BeginAnimation(OpacityProperty, fadeOut);
            return;
        }
        ++_recentTransition;
        RecentActivityRow.BeginAnimation(OpacityProperty, null);
        RecentActivityTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        RecentActivityRow.Opacity = 1;
        RecentActivityTranslate.Y = 0;
        SetRecentActivity(latest);
    }

    private void SetRecentActivity(HistoryEntry? latest)
    {
        _recentEntryId = latest?.Id;
        RecentAppText.Text = latest?.AppName ?? Loc.Get("NoLeftovers");
        RecentMetaText.Text = latest is null ? Loc.Get("HistoryEmptyDescription")
            : $"{latest.ProcessCountText} · {latest.RamText}";
        RecentMetaText.ToolTip = RecentMetaText.Text;
        RecentTimeText.Text = latest?.TimeLabel ?? string.Empty;
        RecentStatusText.Text = latest?.ActionStatus switch
        {
            LeftoverStatus.Ended => Loc.Get("EndedBy"),
            LeftoverStatus.Ignored => Loc.Get("StepperIgnored"),
            LeftoverStatus.Detected => Loc.Get("StepperDetected"),
            _ => string.Empty
        };
        RecentStatusText.ToolTip = RecentStatusText.Text;
        RecentAppIcon.Source = latest?.IconSource;
        RecentAppIcon.Visibility = RecentAppIcon.Source is null ? Visibility.Collapsed : Visibility.Visible;
        RecentAppFallback.Visibility = RecentAppIcon.Source is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateMainMaximizeIcon()
    {
        var maximized = WindowState == WindowState.Maximized;
        IconSwapAnimation.Set(MainMaximizeIcon, MainMaximizeIncomingIcon,
            (Geometry)FindResource(maximized ? "IconRestore" : "IconMaximize"),
            _lastMaximized.HasValue && _lastMaximized.Value != maximized, 145);
        _lastMaximized = maximized;
        MainMaximizeButton.ToolTip = Loc.Get(maximized ? "Restore" : "Maximize");
        System.Windows.Automation.AutomationProperties.SetName(MainMaximizeButton,
            Loc.Get(maximized ? "Restore" : "Maximize"));
    }

    private void OnMainMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMainMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnMainClose(object sender, RoutedEventArgs e) => Close();

    private void AnimateNewLeftover()
    {
        if (!MotionEnabled) return;
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        EventCountText.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.45, 1, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease });
        EventCountTranslate.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease });
    }

    private void UpdateIgnoredState()
    {
        var hasItems = _app.IgnoredApps.Count > 0;
        IgnoredCountText.Text = _app.IgnoredApps.Count.ToString();
        IgnoredCountText.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
        EmptyState.Visibility = hasItems ? Visibility.Collapsed : Visibility.Visible;
        IgnoredListPanel.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
        RemoveButton.IsEnabled = hasItems && IgnoredList.SelectedItem is not null;
        if (_ignoredExpanded)
            AnimateIgnoredLayout();
    }

    private void OnIgnoredToggle(object sender, RoutedEventArgs e)
    {
        _ignoredExpanded = !_ignoredExpanded;
        AnimateIgnoredLayout();
        IgnoredContent.BeginAnimation(OpacityProperty,
            MotionEnabled ? new DoubleAnimation(_ignoredExpanded ? 1 : 0, TimeSpan.FromMilliseconds(180)) : null);
        if (!MotionEnabled) IgnoredContent.Opacity = _ignoredExpanded ? 1 : 0;
        IgnoredChevronRotate.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty,
            MotionEnabled ? new DoubleAnimation(_ignoredExpanded ? 180 : 0, TimeSpan.FromMilliseconds(220))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } } : null);
        if (!MotionEnabled) IgnoredChevronRotate.Angle = _ignoredExpanded ? 180 : 0;
    }

    private void AnimateIgnoredLayout()
    {
        var previousHeight = IgnoredContent.ActualHeight;
        IgnoredBody.Measure(new System.Windows.Size(Math.Max(1, IgnoredContent.ActualWidth), double.PositiveInfinity));
        var contentHeight = _ignoredExpanded ? IgnoredBody.DesiredSize.Height : 0;

        AnimateHeight(IgnoredContent, contentHeight, previousHeight);
        if (_ignoredExpanded)
            Dispatcher.InvokeAsync(() => { if (_ignoredExpanded) MainContent.ScrollToEnd(); },
                System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    private static void AnimateHeight(FrameworkElement element, double target, double? current = null)
    {
        var from = current ?? element.ActualHeight;
        element.BeginAnimation(HeightProperty, null);
        element.Height = target;
        if (MotionEnabled && Math.Abs(from - target) > 0.5)
            element.BeginAnimation(HeightProperty, new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(MotionTiming.LayoutMs))
            { FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    internal void ShowIgnoredApps()
    {
        ShowPage(null, HomeNav);
        if (!_ignoredExpanded)
            OnIgnoredToggle(this, new RoutedEventArgs());
    }

    private void OnPauseResume(object sender, RoutedEventArgs e) => _app.ToggleMonitoring();

    private void OnAnalytics(object sender, RoutedEventArgs e) => _app.OpenAnalytics();

    private void OnGameSettings(object sender, RoutedEventArgs e) => _app.OpenGameSettings();
    private void OnOpenHistory(object sender, RoutedEventArgs e) => _app.OpenHistory();

    private void OnOpenSettings(object sender, RoutedEventArgs e) => _app.OpenSettings();

    private void OnRemoveIgnored(object sender, RoutedEventArgs e)
    {
        if (IgnoredList.SelectedItem is not IgnoredRule rule)
            return;
        if (IgnoredList.ItemContainerGenerator.ContainerFromItem(rule) is not FrameworkElement row)
        {
            _app.RemoveIgnored(rule);
            return;
        }
        RemoveButton.IsEnabled = false;
        if (!MotionEnabled) { _app.RemoveIgnored(rule); return; }
        var animation = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(160));
        animation.Completed += (_, _) => _app.RemoveIgnored(rule);
        row.BeginAnimation(OpacityProperty, animation);
        var translation = new TranslateTransform();
        row.RenderTransform = translation;
        translation.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -3, TimeSpan.FromMilliseconds(160)));
        row.Height = row.ActualHeight;
        row.BeginAnimation(HeightProperty, new DoubleAnimation(row.ActualHeight, 0, TimeSpan.FromMilliseconds(160)));
    }

    private void OnIgnoredSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => UpdateIgnoredState();

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_app.IsExiting)
            return;
        PageHost.Content = null;
        _page?.Close();
        _page = null;
    }
}
