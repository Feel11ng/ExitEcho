using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ExitEcho.App.Localization;
using Button = System.Windows.Controls.Button;

namespace ExitEcho.App;

public partial class MainWindow
{
    private Window? _page;
    private Button? _selected;

    private void RegisterNavigation()
    {
        void Bind(Key key, Action action)
        {
            var command = new RoutedCommand();
            InputBindings.Add(new KeyBinding(command, key, ModifierKeys.Control));
            CommandBindings.Add(new CommandBinding(command, (_, e) => { action(); e.Handled = true; }));
        }
        Bind(Key.D1, () => ShowPage(null, HomeNav));
        Bind(Key.D2, _app.OpenHistory);
        Bind(Key.D3, () => _app.OpenAnalytics());
        Bind(Key.D4, _app.OpenGameSettings);
        Bind(Key.D5, _app.OpenSettings);
        Bind(Key.F, () =>
        {
            _app.OpenHistory();
            if (_page is not HistoryWindow history) return;
            history.Query.Focus();
            history.Query.SelectAll();
        });
    }

    private void OnOverview(object sender, RoutedEventArgs e) => ShowPage(null, HomeNav);

    private void ResizeNavigation()
    {
        bool compact = ActualWidth < 895;
        Rail.Width = compact ? 76 : 202;
        Rail.Tag = compact ? "compact" : null;
        var text = compact ? Visibility.Collapsed : Visibility.Visible;
        SupportText.Visibility = SupportArrow.Visibility = text;
        Wordmark.Visibility = PauseButtonText.Visibility = ResumeButtonText.Visibility = text;
        PauseIcon.Margin = PauseIncomingIcon.Margin = compact ? new Thickness(0) : new Thickness(0,0,8,0);
        PauseButton.ToolTip = compact ? (_app.IsPaused ? ResumeButtonText.Text : PauseButtonText.Text) : null;
    }

    private void RefreshWeek()
    {
        // The dashboard needs totals only. Leave ranking and sorting to Analytics.
        var since = DateTimeOffset.Now.AddDays(-7);
        int events = 0, closed = 0;
        long memory = 0;
        foreach (var item in _app.HistoryEntries)
        {
            if (item.DetectedAt < since) continue;
            ++events;
            closed += item.EndedCount;
            memory += item.EndedBytes;
        }
        InteractionMotion.Count(WeeklyEvents,events);
        InteractionMotion.Count(WeeklyClosed,closed);
        InteractionMotion.Count(WeeklyRam,memory,n => n >= 1_000_000_000
            ? "≈ " + (n / 1e9).ToString("N2",Loc.Culture) + " GB"
            : (n > 0 ? "≈ " : "") + (n / 1e6).ToString("N0",Loc.Culture) + " MB");
    }

    private void OnNavHover(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is not Button { Content: StackPanel content } button) return;
        if (content.RenderTransform is not TranslateTransform offset)
            content.RenderTransform = offset = new TranslateTransform();
        var from = offset.X;
        offset.BeginAnimation(TranslateTransform.XProperty,null);
        offset.X = button.IsMouseOver && InteractionMotion.Allowed(button) ? 3 : 0;
        if (InteractionMotion.Allowed(button))
            offset.BeginAnimation(TranslateTransform.XProperty,InteractionMotion.Move(from,offset.X,160));
    }

    // Keep each page's existing commands and cleanup handlers. The shell owns its visual tree.
    internal void ShowPage(Window? page, Button navigation)
    {
        if (page != _page)
        {
            var previous = _page;
            PageHost.Content = null;
            _page = page;
            previous?.Close();
            if (page != null)
            {
                var body = (Grid)page.Content;
                page.Content = null;
                body.Children.Remove(body.Children.OfType<ChromeTitleBar>().Single());
                body.RowDefinitions[0].Height = new GridLength(0);
                PageHost.Content = body;
            }
        }
        (_selected ?? HomeNav).Tag = null;
        var y = navigation.TranslatePoint(new System.Windows.Point(), NavItems).Y - HomeNav.TranslatePoint(new System.Windows.Point(),NavItems).Y;
        if (!NavItems.IsLoaded || NavItems.ActualHeight == 0) y = NavItems.Children.IndexOf(navigation)*50;
        InteractionMotion.Shift(NavOffset,y,InteractionMotion.Allowed(Rail));
        _selected = navigation;
        navigation.Tag = "active";
        MainContent.Visibility = page == null ? Visibility.Visible : Visibility.Collapsed;
        if (page == null)
        {
            RefreshWeek();
            MainContent.ScrollToTop();
        }
        else if (PageHost.Content is Grid root && root.Children.OfType<ScrollViewer>().FirstOrDefault() is { } scroll)
            scroll.ScrollToTop();
        if (!MotionEnabled) return;
        var slide = new DoubleAnimation(9,0,TimeSpan.FromMilliseconds(210))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop
        };
        PageOffset.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,slide);
        Workspace.BeginAnimation(OpacityProperty,new DoubleAnimation(.55,1,slide.Duration) { FillBehavior = FillBehavior.Stop });
    }
}
