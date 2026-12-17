using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ExitEcho.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var repo = FindRepoRoot();
        var app = new LayoutApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        { Source = new Uri("pack://application:,,,/ExitEcho;component/Resources/Design.xaml") });
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        { Source = new Uri("pack://application:,,,/ExitEcho;component/Resources/Icons.xaml") });

        var localization = typeof(App).Assembly.GetType("ExitEcho.App.Localization.Loc")!;
        var cache = (IDictionary)localization.GetField("Cache", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        cache["ru"] = JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllText(Path.Combine(repo, "ExitEcho.App", "Localization", "strings.ru.json")))!;
        var setLanguage = localization.GetMethod("SetLanguage", BindingFlags.Static | BindingFlags.Public)!;
        setLanguage.Invoke(null, ["ru"]);


        var ignored = (IList)typeof(App).GetProperty("IgnoredApps", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!;
        var history = (IList)typeof(App).GetProperty("HistoryEntries", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!;
        ignored.Clear();
        history.Clear();

        var settings = typeof(App).GetProperty("Settings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!;
        void Theme(string theme)
        {
            settings.GetType().GetProperty("Theme")!.SetValue(settings, theme);
            typeof(App).GetMethod("ApplyTheme", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(app, null);
        }
        settings.GetType().GetProperty("GameMode")!.SetValue(settings, true);
        Theme("dark");
        var typ = typeof(App).Assembly.GetType("ExitEcho.App.HistoryEntry")!;
        int k = 0;
        foreach (var name in new[] { "DemoApp", "Studio", "Orbit", "Player", "DemoApp", "Studio" })
        {
            var entry = Activator.CreateInstance(typ, Guid.NewGuid(), name, DateTimeOffset.Now.AddMinutes(-k * 11 - 1), k % 2 == 0 ? 2 : 1, ((long)84 + k * 23) * 1048576, k % 2 == 1)!;
            if (k % 2 == 1) typ.GetProperty("EndedCount")!.SetValue(entry, 1);
            history.Add(entry); k++;
        }
        var main = new MainWindow(app) { Width = 1060, Height = 720, ShowInTaskbar = false, Left = -4500, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual };
        typeof(App).GetField("_main", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, main);

        main.Show();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        _ = CheckAsync();
        Dispatcher.Run();

        async Task CheckAsync()
        {
            try
            {
                var dir = Path.Combine(repo, "demo101");
                Directory.CreateDirectory(dir);
                var btn = (Button)main.FindName("RailSupport");
                var fill = (FrameworkElement)main.FindName("SupportFill");
                var glow = (Border)main.FindName("SupportGlow");
                var scale = (ScaleTransform)main.FindName("SupportScale");
                var label = (TextBlock)main.FindName("SupportText");
                var pause = (Button)main.FindName("PauseButton");
                var prefs = MotionPreferences.Current;
                void Mode(string mode) => typeof(MotionPreferences).GetMethod("SetMode", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(prefs, [mode]);
                void Hover(bool active) => btn.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = active ? System.Windows.Input.Mouse.MouseEnterEvent : System.Windows.Input.Mouse.MouseLeaveEvent });
                void Pulse() => typeof(MainWindow).GetMethod("PulseSupport", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(main, null);
                void Check(bool ok, string s) { if (!ok) throw new Exception(s); }
                await Task.Delay(350);
                Mode("eco");
                foreach (var width in new[] { 750, 895, 1060 })
                {
                    main.Width = width; main.Height = width == 750 ? 560 : 720; await Task.Delay(90);
                    foreach (var (code, _) in ((string, string)[])localization.GetField("Languages")!.GetValue(null)!)
                    {
                        setLanguage.Invoke(null, [code]); main.UpdateLayout();
                        var pos = btn.TranslatePoint(new Point(), main);
                        var last = (Button)main.FindName("SettingsNav");
                        Check(pos.Y > last.TranslatePoint(new Point(), main).Y + last.ActualHeight && pos.Y + btn.ActualHeight < pause.TranslatePoint(new Point(), main).Y, "overlap " + width);
                        Check(!string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(btn)) && btn.Focusable, "accessibility");
                        Check(label.IsVisible == (width >= 895), "rail " + width);
                        if (label.IsVisible) Check(label.ActualWidth + 53 < btn.ActualWidth && label.Text.Length > 0, code + " text " + label.Text);
                    }
                    setLanguage.Invoke(null, ["ru"]); main.UpdateLayout();
                    if (width == 750) Capture(main, Path.Combine(dir, "compact.png"), 1);
                }
                Console.WriteLine("PASS 27 locales x 3 sizes, focus, bounds, accessible names");
                Hover(true); Pulse(); Check(fill.Opacity == 1 && scale.ScaleX == 1 && !scale.HasAnimatedProperties, "eco"); Hover(false);
                Check(fill.Opacity == 0 && glow.Opacity == 0, "reset");
                foreach (var theme in new[] { "light", "midnight", "oled", "graphite", "system", "dark" })
                {
                    Theme(theme); await Task.Delay(80); Capture(main, Path.Combine(dir, theme + ".png"), 1);
                }
                Console.WriteLine("PASS Eco static, 6 themes rendered");
                Mode("full"); Console.WriteLine("Full=" + prefs.Enabled);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double low = 1, high = 1; bool middle = false;
                using var raw = File.Create(Path.Combine(dir, "button.bgra"));
                var rec = new byte[800 * 208 * 4];
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle((Brush)btn.FindResource("SurfaceBrush"), null, new Rect(0, 0, 200, 52));
                    dc.DrawRectangle(new VisualBrush(btn), null, new Rect((200 - btn.ActualWidth) / 2, 7, btn.ActualWidth, 38));
                }
                clock.Restart();
                for (int i = 0; i < 180; i++)
                {
                    var wait = i * 1000.0 / 60 - clock.Elapsed.TotalMilliseconds;
                    if (wait > 0) await Task.Delay(TimeSpan.FromMilliseconds(wait));
                    if (i == 32) Hover(true); if (i == 79) Pulse(); if (i == 132) Hover(false);
                    var bmp = new RenderTargetBitmap(800, 208, 384, 384, PixelFormats.Pbgra32);
                    bmp.Render(dv); bmp.CopyPixels(rec, 3200, 0); raw.Write(rec);
                    low = Math.Min(low, scale.ScaleX); high = Math.Max(high, scale.ScaleX);
                    middle |= fill.Opacity > 0 && fill.Opacity < 1;
                }
                Console.WriteLine($"min {low} max {high} fill intermediate {middle}, final {scale.ScaleX} {fill.Opacity} {glow.Opacity}");
                Check(!prefs.Enabled || low < .99 && high > 1.08 && middle, "pulse");
                Check(fill.Opacity == 0 && glow.Opacity == 0 && scale.ScaleX == 1, "idle");
                Hover(true); Pulse(); await Task.Delay(60); Mode("eco"); Hover(false);
                Check(!scale.HasAnimatedProperties && glow.Opacity == 0 && fill.Opacity == 0, "cancel");
                Console.WriteLine("PASS idle and mid-pulse Eco switch");

            }
            catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
            finally
            {
                foreach (var window in app.Windows.Cast<Window>().ToArray()) window.Close();
                app.Shutdown();
                Dispatcher.ExitAllFrames();
            }
        }
    }
    private static void Capture(Window window, string path, double scale)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * scale),
            (int)Math.Ceiling(window.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static string FindRepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "ExitEcho.App", "Localization", "strings.ru.json")))
                return directory.FullName;
        throw new DirectoryNotFoundException("ExitEcho repository root was not found.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
    }
}

internal sealed class LayoutApp : App
{
    protected override void OnStartup(StartupEventArgs e) { }
}
