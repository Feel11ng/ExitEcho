using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Point = System.Windows.Point;

namespace ExitEcho.App;

public sealed partial class SignalArt
{
    private const string Library = "ExitEcho.Motion.dll";
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]
    private static extern nint StartScene(nint hwnd);
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]
    private static extern int AddTile(nint scene,int index,nint pixels,int width,int height,int mode,int left,int top);
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]
    private static extern int PlaceScene(nint scene,float x,float y,float width,float height,float top,float bottom,int mode);
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]
    private static extern void StopScene(nint scene);

    private nint _scene;
    private bool _unsupported;
    private int _uploaded;
    private (Rect Bounds,double Top,double Bottom,int Mode)? _placement;
    private readonly System.Windows.Threading.DispatcherTimer _settle = new() { Interval=TimeSpan.FromMilliseconds(440) };
    internal bool Accelerated => _scene != 0;
    private long _lastCommit;
    internal bool BusyRendering => _clock.IsRunning || _settle.IsEnabled ||
        (Accelerated && Environment.TickCount64 - _lastCommit < 1000);

    private void Detach()
    {
        _settle.Stop();
        if (_scene==0) return;
        LayoutUpdated -= Reposition;
        StopScene(_scene);
        _scene=0;
        _uploaded=0;
        _placement=null;
    }

    private void Reposition(object? sender, EventArgs e)
    {
        if (_scene==0 || _owner==null) return;
        if (!IsVisible || ActualWidth<=0 || ActualHeight<=0) return;
        if (!Position())
        {
            _unsupported=true;
            Detach();
            UpdateClock(null,EventArgs.Empty);
        }
    }

    private bool Position()
    {
        if (_owner==null || ActualWidth<=0 || ActualHeight<=0 || !IsDescendantOf(_owner)) return false;
        var dpi=VisualTreeHelper.GetDpi(this);
        var bounds=TransformToAncestor(_owner).TransformBounds(new Rect(RenderSize));
        double top=0,bottom=bounds.Height;
        for (DependencyObject? p=this; p!=null && p!=_owner; p=VisualTreeHelper.GetParent(p))
        {
            if(p is not ScrollContentPresenter viewport) continue;
            var clip=viewport.TransformToAncestor(_owner).TransformBounds(new Rect(viewport.RenderSize));
            top=Math.Max(0,clip.Top-bounds.Top);
            bottom=Math.Min(bottom,clip.Bottom-bounds.Top);
        }
        int mode=Mode=="game"?1:Mode=="pause"?2:0;
        bounds.Scale(dpi.DpiScaleX,dpi.DpiScaleY);
        top=Math.Min(bounds.Height,top*dpi.DpiScaleY);
        bottom=Math.Max(top,bottom*dpi.DpiScaleY);
        var next=(bounds,top,bottom,mode);
        if (_placement==next) return true;
        if ((_uploaded & (1<<mode))==0)
        {
            int count=mode==0 ? 4 : mode==1 ? 6 : 5;
            for (int i=0; i<count; i++)
            {
                using var tile = new Tile(mode,i);
                if (AddTile(_scene,i,tile.Pixels,tile.Width,tile.Height,mode,tile.Left,tile.Top)==0)
                    return false;
            }
            _uploaded|=1<<mode;
        }
        if(PlaceScene(_scene,(float)bounds.X,(float)bounds.Y,(float)bounds.Width,(float)bounds.Height,(float)top,(float)bottom,mode)==0)
            return false;
        _lastCommit=Environment.TickCount64;
        _placement=next;
        return true;
    }

    private bool TryCompose()
    {
        if(_unsupported || _owner==null || (Mode=="pause" && !Accelerated) || ActualWidth<=0 || ActualHeight<=0) return false;
        try
        {
            if (!Accelerated)
            {
                _scene=StartScene(new WindowInteropHelper(_owner).Handle);
                if (Accelerated) LayoutUpdated+=Reposition;
            }
            if (Accelerated && Position())
            {
                KeepRecentPause();
                UnpinLayers();
                _settle.Stop();
                if (Mode=="pause") _settle.Start();
                InvalidateVisual();
                return true;
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { System.Diagnostics.Debug.WriteLine(e.Message); }
        _unsupported=true;
        Detach();
        return false;
    }

    // Rendering sources for tests/MotionAssets. No staging bitmaps in the live scene.
    private static BitmapSource Sprite(int index)
    {

        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(150,110));
            DrawSymbol(dc,index==2?0:1,index==2?1:0,0,index);
            dc.Pop();
        }
        var image = new RenderTargetBitmap(600,440,192,192,PixelFormats.Pbgra32);
        image.Clear();
        image.Render(visual);
        return image;
    }
}
