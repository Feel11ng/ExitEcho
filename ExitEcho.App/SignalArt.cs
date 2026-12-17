using System.Windows;
using System.Windows.Media;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Pen = System.Windows.Media.Pen;
using System.Windows.Media.Imaging;

namespace ExitEcho.App;

// One local clock per visible illustration. No rendering subscription survives unloading.
public sealed partial class SignalArt : FrameworkElement
{
    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
        nameof(Mode), typeof(string), typeof(SignalArt), new FrameworkPropertyMetadata("watch", FrameworkPropertyMetadataOptions.AffectsRender, (o, _) => ((SignalArt)o).ChangeMode()));
    public string Mode { get => (string)GetValue(ModeProperty); set => SetValue(ModeProperty, value); }

    private static readonly Geometry Controller = Geometry.Parse("M-48,-50 Q-74,-50 -80,-22 L-95,39 C-101,69 -75,79 -56,56 L-33,29 H33 L56,56 C75,79 101,69 95,39 L80,-22 Q74,-50 48,-50 L25,-46 H-25 Z");
    // Cache the translucent strands at 2x and composite four depth layers per state.
    // Pin layers only while the software renderer needs them. A quick return
    // can still reuse a previous mode until the next collection.
    private static readonly WeakReference<BitmapSource[]>?[] Waves = new WeakReference<BitmapSource[]>?[3];
    private readonly BitmapSource[]?[] _visibleLayers = new BitmapSource[]?[3];

    private void UnpinLayers() => Array.Clear(_visibleLayers);

    // Repeated pause/resume would otherwise decode four large WPF bitmaps
    // after each collection. Keep only the most recent pause for a short burst.
    private BitmapSource[]? _recentPause;
    private System.Windows.Threading.DispatcherTimer? _pauseExpiry;
    private void KeepRecentPause()
    {
        if (_visibleLayers[2] is not { } layers) return;
        _recentPause = layers;
        if (_pauseExpiry == null)
        {
            _pauseExpiry = new() { Interval = TimeSpan.FromSeconds(8) };
            _pauseExpiry.Tick += (_, _) => ForgetPause();
        }
        _pauseExpiry.Stop();
        _pauseExpiry.Start();
    }

    private void ForgetPause()
    {
        _pauseExpiry?.Stop();
        _recentPause = null;
    }

    private BitmapSource[] Layers(int mode)
    {
        if (_visibleLayers[mode] is { } current) return current;
        if (mode == 2 && _recentPause != null) return _visibleLayers[mode]=_recentPause;
        if (Waves[mode] is { } weak && weak.TryGetTarget(out var cached))
            return _visibleLayers[mode]=cached;
        var result = new BitmapSource[4];
        for (int layer=0; layer<4; layer++)
        {
            using var tile = new Tile(mode,layer);
            result[layer]=tile.WaveImage();
        }
        Waves[mode]=new(result);
        return _visibleLayers[mode]=result;
    }

    private static void RenderWave(RenderTargetBitmap target, int mode, int layer)
    {
        var a = mode == 1 ? Colors.MediumPurple : mode == 2 ? Colors.Coral : Colors.DodgerBlue;
        var b = mode == 1 ? Colors.HotPink : mode == 2 ? Colors.Gold : Colors.Turquoise;
        var visual = new DrawingVisual();
        using (var ctx = visual.RenderOpen()) DrawStrands(ctx,a,b,layer,1);
        target.Render(visual);
    }

    private static void DrawStrands(DrawingContext ctx, Color a, Color b, int layer, int stride)
    {
        var ink = new LinearGradientBrush { StartPoint=new Point(0,0), EndPoint=new Point(1,0) };
        ink.GradientStops.Add(new GradientStop(Color.FromArgb(0,a.R,a.G,a.B),.16));
        ink.GradientStops.Add(new GradientStop(a,.31+layer*.04));
        ink.GradientStops.Add(new GradientStop(b,.58+layer*.055));
        ink.GradientStops.Add(new GradientStop(a,.98));
        for (int j=layer*10;j<layer*10+10;j+=stride)
        {
            double t = j/39d;
            var curve = new StreamGeometry();
            using (var path = curve.Open())
            {
                for (int i=0;i<=88;i++)
                {
                    double x = i*6d, u = (x-284)/180;
                    double y = 110+Math.Sin(5*u+3.3*t)*52+Math.Cos(3*u-5*t)*25+(t-.5)*43;
                    if (i==0) path.BeginFigure(new Point(x,y),false,false);
                    else path.LineTo(new Point(x,y),true,false);
                }
            }
            ctx.PushOpacity(.26+.56*Math.Pow(Math.Cos(t*Math.PI*2),4));
            ctx.DrawGeometry(null,new Pen(ink,stride == 1 ? 1.1 : 1.5),curve);
            ctx.Pop();
        }
    }

    private TimeSpan? _lastFrame;
    private double _phase;
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private Window? _owner;
    private double _start, _fromGame, _fromPause, _game, _pause;
    internal bool Running => Accelerated || _clock.IsRunning;

    internal static void ReleaseTextures()
    {
        Array.Clear(Waves);
    }

    public SignalArt()
    {
        _settle.Tick += (_,_) =>
        {
            Detach();
            _game=0;
            _pause=1;
            _start=-1;
            InvalidateVisual();
        };
        Loaded += (_, _) =>
        {
            _owner = Window.GetWindow(this);
            if (_owner != null) _owner.StateChanged += UpdateClock;
            MotionPreferences.Current.PropertyChanged += UpdateClock;
            UpdateClock(null, EventArgs.Empty);
        };
        Unloaded += (_, _) =>
        {
            if (_owner != null) _owner.StateChanged -= UpdateClock;
            ForgetPause();
            UnpinLayers();
            _owner = null;
            MotionPreferences.Current.PropertyChanged -= UpdateClock;
            Stop();
        };
        IsVisibleChanged += (_, _) => UpdateClock(null, EventArgs.Empty);
    }

    private void Frame(object? sender, EventArgs e)
    {
        var stamp = ((RenderingEventArgs)e).RenderingTime;
        if (_lastFrame == stamp) return;
        // Bound only decorative travel. State transitions still follow real elapsed time.
        if (_lastFrame is { } last)
            _phase += 1.35 * Math.Clamp((stamp-last).TotalSeconds,0,.04);
        _lastFrame = stamp;
        InvalidateVisual();
    }

    private void Stop()
    {
        Detach();
        if (!_clock.IsRunning) return;
        CompositionTarget.Rendering -= Frame;
        _clock.Stop();
        _lastFrame = null;
    }

    private void UpdateClock(object? sender, EventArgs e)
    {
        if (_owner is { WindowState: not WindowState.Minimized, IsVisible: true } && IsVisible && MotionPreferences.Current.Enabled)
        {
            if (!_clock.IsRunning && TryCompose()) return;
            if (!Running && (Mode != "pause" || _pause < 1))
            {
                _clock.Start();
                CompositionTarget.Rendering += Frame;
            }
        }
        else
        {
            Stop();
            UnpinLayers();
            if (!MotionPreferences.Current.Enabled)
            {
                ForgetPause();
                ReleaseTextures();
            }
            _game = Mode == "game" ? 1 : 0;
            _pause = Mode == "pause" ? 1 : 0;
            _start = -1;
            InvalidateVisual();
        }
    }

    private void ChangeMode()
    {
        _fromGame = _game;
        _fromPause = _pause;
        _start = _clock.Elapsed.TotalSeconds;
        UpdateClock(null, EventArgs.Empty);
    }

    private static Color Blend(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R+(b.R-a.R)*t), (byte)(a.G+(b.G-a.G)*t), (byte)(a.B+(b.B-a.B)*t));

    // Keep only the current dimensions and colour, never one entry per phase.
    private RectangleGeometry? _clip;
    private ScaleTransform? _canvasScale, _symbolScale;
    private TranslateTransform? _symbolCenter;
    private RadialGradientBrush? _glow;
    private Color _glowColor;

    private static T Frozen<T>(T value) where T : Freezable
    {
        value.Freeze();
        return value;
    }

    private static class SymbolInk
    {
        internal static readonly Pen Cross = Frozen(new Pen(Brushes.White,6)
            { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round });
        internal static readonly SolidColorBrush Shadow = Frozen(new SolidColorBrush(Color.FromRgb(51,30,112)));
        internal static readonly LinearGradientBrush Body = Frozen(new LinearGradientBrush(Color.FromRgb(72,59,147),Color.FromRgb(19,15,51),77));
        internal static readonly TranslateTransform Depth = Frozen(new TranslateTransform(0,6));
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 1 || ActualHeight < 1) return;
        if (Accelerated)
        {
            var color = Mode=="game" ? Colors.MediumPurple : Mode=="pause" ? Colors.Coral : Colors.DodgerBlue;
            var backdrop = new RadialGradientBrush(Color.FromArgb(78,color.R,color.G,color.B),Color.FromArgb(0,color.R,color.G,color.B));
            dc.DrawRectangle(backdrop,null,new Rect(RenderSize));
            return;
        }
        double time = _clock.Elapsed.TotalSeconds;
        double phase = _phase;
        double t0 = Math.Clamp((time - _start) / .48, 0, 1);
        double mix = t0*t0*(3-2*t0);
        _game = _fromGame*(1-mix) + (Mode == "game" ? mix : 0);
        _pause = _fromPause*(1-mix) + (Mode == "pause" ? mix : 0);
        if (_pause == 1 && Mode == "pause") Stop();
        var a = Blend(Blend(Colors.DodgerBlue,Colors.MediumPurple,_game),Colors.Coral,_pause);
        if (_clip == null || _clip.Rect.Size != RenderSize)
        {
            _clip = Frozen(new RectangleGeometry(new Rect(RenderSize),16,16));
            _canvasScale = Frozen(new ScaleTransform(ActualWidth/420,ActualHeight/220));
            _symbolCenter = Frozen(new TranslateTransform(ActualWidth*.59,ActualHeight*.5));
            double scale = Math.Min(ActualHeight/220,ActualWidth/350);
            _symbolScale = Frozen(new ScaleTransform(scale,scale));
        }
        if (_glow == null || _glowColor != a)
        {
            _glowColor = a;
            _glow = Frozen(new RadialGradientBrush(Color.FromArgb(78,a.R,a.G,a.B),Color.FromArgb(0,a.R,a.G,a.B)));
        }
        dc.PushClip(_clip);
        dc.PushTransform(_canvasScale);
        dc.DrawEllipse(_glow,null,new Point(250,110),233,165);
        double height = 1-.74*_pause-.34*_game;
        void DrawWaves(int mode,double opacity)
        {
            if (opacity <= 0) { _visibleLayers[mode]=null; return; }
            // Static illustrations use vector paths only, without the 2x animation textures.
            if (!MotionPreferences.Current.Enabled)
            {
                var end = mode == 1 ? Colors.HotPink : mode == 2 ? Colors.Gold : Colors.Turquoise;
                dc.PushOpacity(opacity);
                dc.PushTransform(new TranslateTransform(-54,110*(1-height)));
                dc.PushTransform(new ScaleTransform(1,height));
                for (int layer=0;layer<4;layer++) DrawStrands(dc,a,end,layer,2);
                dc.Pop(); dc.Pop(); dc.Pop();
                return;
            }
            var layers = Layers(mode);
            for (int j=0;j<layers.Length;j++)
            {
                double t = (j+.5)/4;
                double x = 26*Math.Sin(.78*phase + 2.8*t)+9*Math.Cos(phase*1.25 - 3*t);
                double swell = height*(.94+.10*Math.Cos(phase-3*t));
                dc.PushOpacity(opacity*(.87+.13*Math.Sin(phase+5*t)));
                dc.DrawImage(layers[j],new Rect(x-54,110*(1-swell)+height*6*Math.Sin(phase+4*t),528,220*swell));
                dc.Pop();
            }
        }
        DrawWaves(0,Math.Max(0,1-_game-_pause));
        DrawWaves(1,.52*_game);
        DrawWaves(2,_pause);
        dc.Pop();
        if (_game <= 0 && _pause <= 0) { dc.Pop(); return; }
        dc.PushTransform(_symbolCenter);
        dc.PushTransform(_symbolScale);
        DrawSymbol(dc,_game,_pause,phase,-1);
        dc.Pop(); dc.Pop(); dc.Pop();
    }

    private static void DrawSymbol(DrawingContext dc,double game,double pause,double phase,int index)
    {
        if (game > 0)
        {
            dc.PushOpacity(game);
            dc.PushTransform(new TranslateTransform(0,7*Math.Sin(phase*1.1) + (1-game)*24));
            dc.PushTransform(game == 1 ? Transform.Identity : new ScaleTransform(.76+.24*game,.76+.24*game));
            dc.PushTransform(new RotateTransform(index>=0 ? 0 : -12 + 4*Math.Sin(phase*.95)));
            double pulse = .5+.5*Math.Sin(phase*1.6);
            var lightColor = Blend(Colors.DeepSkyBlue,Colors.HotPink,pulse);
            var halo = new RadialGradientBrush(Color.FromArgb((byte)(110+85*pulse),lightColor.R,lightColor.G,lightColor.B),
                Color.FromArgb(0,lightColor.R,lightColor.G,lightColor.B));
            if(index!=1) dc.DrawEllipse(halo,null,new Point(0,9),143,94);
            if(index==0) { dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop(); return; }
            var body = Controller;
            var rim = new LinearGradientBrush(Colors.Aqua,Colors.HotPink,22+75*pulse);
            dc.PushTransform(SymbolInk.Depth);
            dc.DrawGeometry(SymbolInk.Shadow, new Pen(rim,2),body);
            dc.Pop();
            dc.DrawGeometry(SymbolInk.Body,new Pen(rim,2.4),body);
            var light = SymbolInk.Cross;
            var stick = new Pen(rim,1.3);
            dc.DrawLine(light,new Point(-61,-14),new Point(-39,-14));
            dc.DrawLine(light,new Point(-50,-25),new Point(-50,-3));
            for (int k=-1; k<=1; k+=2)
            {
                dc.DrawEllipse(Brushes.MidnightBlue,stick,new Point(k*22,10),12,12);
                dc.DrawEllipse(Brushes.SlateBlue,null,new Point(k*22,9),8,8);
                dc.DrawEllipse(Brushes.HotPink,null,new Point(51+12*k,-14),5,5);
                dc.DrawEllipse(Brushes.Aquamarine,null,new Point(51,-14+12*k),5,5);
            }
            dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
        }
        if (pause > 0)
        {
            dc.PushOpacity(pause);
            foreach (int k in new[]{-1,1})
                dc.DrawRoundedRectangle(Brushes.PapayaWhip,null,new Rect(k*18-9,-34,18,68),6,6);
            dc.Pop();
        }
    }
}
