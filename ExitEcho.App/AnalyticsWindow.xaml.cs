using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using ExitEcho.App.Localization;
using ExitEcho.Core;
using Button = System.Windows.Controls.Button;
using Brush = System.Windows.Media.Brush;
using Point = System.Windows.Point;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace ExitEcho.App;

public partial class AnalyticsWindow : Window
{
    private readonly App _app;
    private int _period = 7, _metric;
    private IReadOnlyList<UsagePoint> _points = [];
    private bool _saved;
    private readonly List<TextBlock> _labels = [];
    private readonly List<(Point Position, string Text)> _dots = [];
    private readonly List<UIElement> _cursor = [];
    internal Guid? Selected { get; private set; }

    internal AnalyticsWindow(App app)
    {
        _app = app;
        InitializeComponent();
        SourceInitialized += (_, _) => app.ApplyWindowTheme(this);
        app.HistoryEntries.CollectionChanged += Changed;
        Loc.LanguageChanged += Refresh;
        Closed += (_, _) =>
        {
            app.HistoryEntries.CollectionChanged -= Changed;
            Loc.LanguageChanged -= Refresh;
        };
        Refresh();
    }

    private void Changed(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (Selected != null && !_app.HistoryEntries.Any(x => x.Id == Selected)) SelectEvent(null);
        SummaryRows();
    }

    private Style ButtonStyle(bool active) => (Style)FindResource(active ? "SelectedTab" : "SecondaryButtonStyle");
    private void Refresh()
    {
        Periods.Children.Clear();
        foreach (var days in new[] { 1, 7, 30, 0 })
        {
            var button = new Button
            {
                Content = new TextBlock
                {
                    Text = days == 0 ? Loc.Get("All") : Loc.Format("DayRange", days),
                    Foreground = Ink(_period == days ? "ButtonTextBrush" : "TextBrush")
                },
                Style = ButtonStyle(_period == days), Margin = new Thickness(4,0,0,0)
            };
            button.Click += (_, _) => { _period = days; Refresh(); };
            Periods.Children.Add(button);
        }
        SummaryRows();
        MakeTabs();
        UpdateCharts();
    }

    private static string Memory(long bytes) => bytes >= 1000000000
        ? (bytes / 1e9).ToString("N2", Loc.Culture) + " GB" : (bytes / 1e6).ToString("N1", Loc.Culture) + " MB";

    private void SummaryRows()
    {
        var summary = Summary.From(_app.HistoryEntries, _period == 0 ? DateTimeOffset.MinValue :
            DateTimeOffset.Now.AddDays(-_period));
        InteractionMotion.Count(Events,summary.Events);
        InteractionMotion.Count(ClosedNumber,summary.Closed);
        AutoNumber.Text = summary.Automatic == 0 ? "" : $"⚡ {summary.Automatic}";
        AutoNumber.ToolTip = Loc.Get("Rules");
        InteractionMotion.Count(MemoryNumber,summary.Memory,n => "≈ " + Memory(n));
        Empty.Visibility = summary.Ranking.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Ranks.Children.Clear();
        foreach (var row in summary.Ranking)
        {
            var grid = new Grid { Margin = new Thickness(8,6,8,6) };
            foreach (var w in new[] { 0.9, 1, 0.28, 0.72, 0.65 })
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
            void Add(UIElement element, int col) { Grid.SetColumn(element,col); grid.Children.Add(element); }
            var button = new Button { Style = ButtonStyle(false), Content = new TextBlock
                { Text = row.Name, TextTrimming = TextTrimming.CharacterEllipsis }, ToolTip = row.Path ?? row.Name,
                Padding = new Thickness(9,4,9,4), HorizontalContentAlignment = HorizontalAlignment.Left };
            button.Click += (_, _) => SelectEvent(row.Latest);
            Add(button,0);
            var track = new Grid { Height = 6, Margin = new Thickness(14,0,10,0) };
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(row.Events,GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(summary.Ranking[0].Events-row.Events,GridUnitType.Star) });
            track.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "SecondaryBrush");
            var bar = new Border { CornerRadius = new CornerRadius(3) };
            bar.SetResourceReference(Border.BackgroundProperty,"AccentBrush");
            bar.Loaded += (_,_) =>
            {
                if (!InteractionMotion.Allowed(bar)) return;
                var grow = new ScaleTransform();
                bar.RenderTransform = grow;
                grow.BeginAnimation(ScaleTransform.ScaleXProperty,InteractionMotion.Move(0,1,580));
            };
            track.Children.Add(bar);
            Add(track,1);
            var values = new[] { row.Events.ToString(), "✓ " + row.Closed, row.Closed == 0 ? "—" : "≈ " + Memory(row.Memory) };
            for (int i=0; i<3; i++)
            {
                var cell = new TextBlock { Text = values[i], VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = i == 2 ? HorizontalAlignment.Right : HorizontalAlignment.Center,
                    ToolTip = Loc.Get(new[] {"Detections","ClosedCount","Estimated"}[i]), FontSize = 12 };
                cell.SetResourceReference(TextBlock.ForegroundProperty, i == 0 ? "TextBrush" : "MutedBrush");
                Add(cell,i+2);
            }
            Ranks.Children.Add(grid);
        }
    }

    internal void SelectEvent(Guid? id)
    {
        Selected = id;
        _saved = false;
        _metric = 0;
        MakeTabs();
        UpdateCharts();
    }

    private void BackToMachine(object sender, RoutedEventArgs e) => SelectEvent(null);
    private void History(object sender, RoutedEventArgs e) => _app.OpenHistory();

    private void MakeTabs()
    {
        Metrics.Children.Clear();
        _labels.Clear();
        var names = new[] { "CPU", "RAM", "GPU", Selected == null ? Loc.Get("Disk") : "I/O",
            Selected == null ? Loc.Get("Network") : "TCP" };
        for (int i = 0; i < names.Length; i++)
        {
            var index = i;
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = names[i], FontSize = 11, Opacity = 0.9, TextAlignment = TextAlignment.Center });
            var value = new TextBlock { FontSize = 14, TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0,3,0,0), FlowDirection = System.Windows.FlowDirection.LeftToRight };
            _labels.Add(value);
            foreach (var label in new[] { (TextBlock)panel.Children[0], value })
                label.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground")
                {
                    RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1)
                });
            panel.Children.Add(value);
            var button = new Button { Content = panel, Style = ButtonStyle(_metric == i),
                Padding = new Thickness(3,8,3,8), Margin = new Thickness(3,0,3,0) };
            button.Click += (_, _) =>
            {
                _metric = index;
                for (int j=0; j<5; j++) ((Button)Metrics.Children[j]).Style = ButtonStyle(j == index);
                Draw();
            };
            Metrics.Children.Add(button);
        }
    }

    private double? Value(UsagePoint p, int i) => i switch
    {
        0 => p.Cpu, 1 => p.Ram, 2 => p.Gpu, 3 => Selected == null ? p.Disk : p.Io,
        _ => Selected == null ? p.Network : p.Tcp
    };

    private string Format(double? v, int i)
    {
        if (v == null) return "—";
        if (i == 1) return Memory((long)(v.Value * 1e6));
        if (i == 4 && Selected != null) return v.Value.ToString("N0", Loc.Culture);
        if (i >= 3 && v < 1) return (v.Value * 1000).ToString("N1", Loc.Culture) + " KB/s";
        return v.Value.ToString("N1", Loc.Culture) + (i >= 3 ? " MB/s" : " %");
    }

    internal void UpdateCharts()
    {
        Back.Visibility = Selected == null ? Visibility.Collapsed : Visibility.Visible;
        if (Selected is Guid id && _app.HistoryEntries.FirstOrDefault(e => e.Id == id) is {} item)
        {
            bool active = _app.IsTracking(id);
            if (!_saved) _points = _app.ReadPoints(id);
            _saved = !active;
            SourceName.Text = item.AppName + "   ·   " + item.DetectedAt.LocalDateTime.ToString("g", Loc.Culture);
            SourceName.ToolTip = item.ExecutablePath;
            int count = _points.Count == 0 ? item.ProcessCount : _points[^1].Count;
            SourceTime.Text = Loc.Get(active ? "Live" : "HistoryHeading") + "   ·   " +
                Loc.Format(Loc.PluralKey("Process", count), count) + (_points.Count == 0 ? "   ·   " + item.RamText : "");
        }
        else
        {
            _points = _app.Machine;
            SourceName.Text = Loc.Get("Machine");
            SourceName.ToolTip = null;
            SourceTime.Text = Loc.Get(_app.IsPaused ? "MainPaused" : "Live");
        }
        for (int i = 0; i < _labels.Count; i++)
            _labels[i].Text = _points.Count == 0 ? "—" : Format(Value(_points[^1], i), i);
        Draw();
    }

    private void ResizePlot(object sender, SizeChangedEventArgs e) => Draw();
    private Brush Ink(string key) => (Brush)FindResource(key);
    private TextBlock Label(string text, double x, double y, double align = 0)
    {
        var label = new TextBlock { Text = text, Foreground = Ink("MutedBrush"), FontSize = 11, IsHitTestVisible = false };
        label.Measure(new System.Windows.Size(double.PositiveInfinity,double.PositiveInfinity));
        Canvas.SetLeft(label, x - align * label.DesiredSize.Width);
        Canvas.SetTop(label,y);
        Plot.Children.Add(label);
        return label;
    }

    private (Guid? Id,int Metric)? _lastSeries;
    private DateTimeOffset? _lastSample;

    private void Draw()
    {
        _dots.Clear();
        _cursor.Clear();
        Plot.Children.Clear();
        var width = Plot.ActualWidth - 96;
        if (width < 50) return;
        var values = _points.Select(p => Value(p,_metric)).ToArray();
        NoData.Text = Loc.Get(_app.IsPaused && Selected == null ? "MainPaused" : "NoSamples");
        NoData.Visibility = values.Any(v => v.HasValue) ? Visibility.Collapsed : Visibility.Visible;
        if (!values.Any(v => v.HasValue)) return;
        var peak = Math.Max(values.Max() ?? 0, _metric is 0 or 2 ? 1 : 0.001);
        if (_metric == 4 && Selected != null) peak = Math.Max(2, Math.Ceiling(peak / 2) * 2);
        for (int k = 0; k <= 2; k++)
        {
            var y = 16 + 52*k;
            Plot.Children.Add(new Line { X1 = 6, X2 = 6 + width, Y1 = y, Y2 = y, Stroke = Ink("BorderBrush") });
            Label(Format(peak*(2-k)/2,_metric), Plot.ActualWidth-2, y-8,1);
        }
        var lines = new Canvas { IsHitTestVisible=false };
        Plot.Children.Add(lines);
        var span = Math.Max(0.01, (_points[^1].Time-_points[0].Time).TotalSeconds);
        var series = new PointCollection();
        void Segment()
        {
            if (series.Count > 1)
            {
                var fill = new PointCollection(series) { new Point(series[^1].X,120), new Point(series[0].X,120) };
                lines.Children.Add(new Polygon { Points=fill, Fill=Ink("AccentBrush"), Opacity=0.13 });
                lines.Children.Add(new Polyline { Points=series, Stroke=Ink("AccentBrush"), StrokeThickness=2.3,
                    StrokeLineJoin=PenLineJoin.Round });
            }
            series = new PointCollection();
        }
        for (int j = 0; j < values.Length; j++)
        {
            if (values[j] is not double value) { Segment(); continue; }
            var x = 6 + width * Math.Clamp((_points[j].Time-_points[0].Time).TotalSeconds/span,0,1);
            var point = new Point(x,120 - value/peak*104);
            series.Add(point);
            _dots.Add((point, _points[j].Time.ToLocalTime().ToString("HH:mm:ss") + "   " + Format(value,_metric)));
        }
        Segment();
        foreach (var index in new[] {0, (_points.Count-1)/2, _points.Count-1}.Distinct())
        {
            var ratio = Math.Clamp((_points[index].Time-_points[0].Time).TotalSeconds/span,0,1);
            Label(_points[index].Time.ToLocalTime().ToString("HH:mm:ss"),6+width*ratio,133,ratio);
        }
        foreach (var dot in _dots)
        {
            var marker = new Ellipse { Width=5, Height=5, Fill=Ink("AccentBrush") };
            Canvas.SetLeft(marker,dot.Position.X-2.5);
            Canvas.SetTop(marker,dot.Position.Y-2.5);
            lines.Children.Add(marker);
        }

        bool fresh = _lastSeries != (Selected,_metric);
        if (InteractionMotion.Allowed(Plot) && (fresh || _lastSample != _points[^1].Time))
        {
            double from = fresh || _dots.Count < 2 ? 0 : _dots[^2].Position.X;
            var bounds = new Rect(0,0,width+12,130);
            var clip = new RectangleGeometry(bounds);
            lines.Clip = clip;
            clip.BeginAnimation(RectangleGeometry.RectProperty,new RectAnimation(
                new Rect(0,0,from,130),bounds,TimeSpan.FromMilliseconds(fresh ? 690 : 370))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });
        }
        _lastSeries = (Selected,_metric);
        _lastSample = _points[^1].Time;
    }

    private void LeavePlot(object sender, MouseEventArgs e)
    {
        foreach (var el in _cursor) Plot.Children.Remove(el);
        _cursor.Clear();
    }

    private void Hover(object sender, MouseEventArgs e)
    {
        LeavePlot(sender,e);
        if (_dots.Count == 0) return;
        var x = e.GetPosition(Plot).X;
        var dot = _dots.MinBy(d => Math.Abs(d.Position.X-x));
        var guide = new Line { X1=dot.Position.X, X2=dot.Position.X, Y1=12, Y2=120,
            Stroke=Ink("AccentBrush"), Opacity=.65, IsHitTestVisible=false };
        _cursor.Add(guide);
        Plot.Children.Add(guide);
        var tip = Label(dot.Text, Math.Clamp(dot.Position.X,80,Plot.ActualWidth-100), dot.Position.Y<55 ? 93 : 14, .5);
        tip.Background=Ink("SurfaceBrush");
        tip.Foreground=Ink("TextBrush");
        _cursor.Add(tip);
    }
}
