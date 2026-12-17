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

        var setTheme = typeof(App).GetMethod("SetTheme", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var ignored = (IList)typeof(App).GetProperty("IgnoredApps", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!;
        var history = (IList)typeof(App).GetProperty("HistoryEntries", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!;
        ignored.Clear();
        history.Clear();
        var main = new MainWindow(app);
        typeof(App).GetField("_main", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(app, main);
        setTheme.Invoke(app, ["dark"]);
        main.Show();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        _ = CheckAsync();
        Dispatcher.Run();

        async Task CheckAsync()
        {
            try
            {
                if (Environment.GetEnvironmentVariable("EXITECHO_EXPECT_REDUCED_MOTION") == "1")
                    Assert(!SystemParameters.ClientAreaAnimation, "Windows reduced motion setting was not observed");
                var screenshots = Path.Combine(repo, "artifacts", "ui");
                Directory.CreateDirectory(screenshots);
                var toggle = (Button)main.FindName("IgnoredToggle")!;
                var content = (FrameworkElement)main.FindName("IgnoredContent")!;
                var pause = (FrameworkElement)main.FindName("PauseButton")!;
                var recent = (FrameworkElement)main.FindName("RecentActivityRow")!;
                var fixedRecentTop = Bounds(recent, main).Top;
                foreach (var language in new[] { "ru", "en" })
                {
                    setLanguage.Invoke(null, [language]);
                    foreach (var theme in new[] { "dark", "light" })
                    {
                        setTheme.Invoke(app, [theme]);
                        foreach (var ruleCount in new[] { 0, 1, 5 })
                        {
                            ignored.Clear();
                            for (var index = 0; index < ruleCount; index++)
                                ignored.Add(new IgnoredRule("Application " + index));
                            await Task.Delay(60);
                            CheckGeometry($"{language}/{theme}/{ruleCount}/collapsed", expanded: false);

                            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            await Task.Delay(70);
                            CheckGeometry($"{language}/{theme}/{ruleCount}/opening", expanded: true);
                            await Task.Delay(300);
                            CheckGeometry($"{language}/{theme}/{ruleCount}/expanded", expanded: true);
                            main.Height = main.MinHeight;
                            main.Width = main.MinWidth;
                            await Task.Delay(50);
                            CheckGeometry($"{language}/{theme}/{ruleCount}/minimum", expanded: true);

                            if (language == "ru" && ruleCount is 0 or 5)
                                foreach (var scale in new[] { 1d, 1.25, 1.5 })
                                    Capture(main, Path.Combine(screenshots,
                                        $"main-layout-ru-{theme}-{(ruleCount == 0 ? "empty" : "filled")}-{scale * 100:0}.png"), scale);
                            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            await Task.Delay(300);
                            main.Height = 680;
                            main.Width = 980;
                            await Task.Delay(80);
                            CheckGeometry($"{language}/{theme}/{ruleCount}/closed", expanded: false);
                        }
                    }
                }
                var preferences = (Window)Activator.CreateInstance(typeof(SettingsWindow),
                    BindingFlags.NonPublic | BindingFlags.Instance, null, [app], null)!;
                preferences.Width = preferences.MinWidth;
                preferences.Show();
                var languages = ((string Code, string Label)[])localization.GetField("Languages")!.GetValue(null)!;
                foreach (var (language, _) in languages)
                {
                    setLanguage.Invoke(null, [language]);
                    await Task.Delay(45);
                    preferences.UpdateLayout();
                    var updateSwitch = (FrameworkElement)preferences.FindName("UpdatesToggle")!;
                    var support = (Button)preferences.FindName("SupportLink")!;
                    Assert(support.IsVisible && support.Focusable && support.ActualWidth >= 70 &&
                        !string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(support)),
                        "Support button " + language);
                    var motion = (ComboBox)preferences.FindName("MotionCombo")!;
                    Assert(updateSwitch.ActualWidth >= 40 && motion.SelectedIndex >= 0, "Settings controls " + language);
                    Assert(!string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(updateSwitch)),
                        "Update label " + language);
                    Assert(preferences.FlowDirection == (language is "ar" or "he" ?
                        FlowDirection.RightToLeft : FlowDirection.LeftToRight), "Direction " + language);
                    if (language is "ru" or "ar" or "zh-CN" or "de")
                        Capture(preferences, Path.Combine(screenshots, $"settings-{language}.png"), 1);
                }
                preferences.Close();
                setLanguage.Invoke(null, ["en"]);
                Console.WriteLine($"PASS: {languages.Length} settings locales, update label and direction");
                var art = (SignalArt)main.FindName("Signal")!;
                bool Running() => (bool)typeof(SignalArt).GetProperty("Running",BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(art)!;
                Assert(Running() == MotionPreferences.Current.Enabled,"Motion preference respected");
                var prefs = MotionPreferences.Current;
                Console.WriteLine($"AUTO enabled={prefs.Enabled}, cpu={Environment.ProcessorCount}");
                if (Environment.GetEnvironmentVariable("EXITECHO_EXPECT_ECO") == "1")
                    Assert(!Running() && !prefs.Enabled, "Expected static graphics");
                var change = typeof(MotionPreferences).GetMethod("SetMode",BindingFlags.NonPublic | BindingFlags.Instance)!;
                change.Invoke(prefs, ["eco"]);
                Assert(!Running() && !prefs.Enabled,"Economy clock");
                change.Invoke(prefs, ["full"]);
                await Task.Delay(300);
                Assert(Running() == SystemParameters.ClientAreaAnimation,"Full mode respects Windows");
                change.Invoke(prefs, ["auto"]);
                Assert(Running() == prefs.Enabled,"Automatic restore");
                main.WindowState = WindowState.Minimized;
                await Task.Delay(180);
                Assert(!Running(),"Minimized renderer must stop");
                main.WindowState = WindowState.Normal;
                await Task.Delay(270);
                Assert(Running() == MotionPreferences.Current.Enabled,"Renderer after restore");
                var pauseButton = (Button)main.FindName("PauseButton")!;
                var buttonWidth = pauseButton.ActualWidth;
                pauseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(250);
                await Task.Delay(420);
                Assert(IsPaused() && !Running(), "Paused renderer did not stop");
                Assert(Math.Abs(pauseButton.ActualWidth - buttonWidth) < 1, "Pause button width changed");
                pauseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(250);
                Assert(!IsPaused() && Running() == MotionPreferences.Current.Enabled, "Resume button did not resume monitoring");
                Assert(Math.Abs(pauseButton.ActualWidth - buttonWidth) < 1, "Resume button width changed");

                var historyButton = FindParent<Button>(recent)!;
                historyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(100);
                Assert(((ContentControl)main.FindName("PageHost")!).Content is Grid && (string?)((Button)main.FindName("HistoryNav")!).Tag == "active",
                    "Recent activity click did not open History");
                Assert(!Running(), "Inactive overview kept rendering");
                Console.WriteLine("PASS: animation clock minimized, restored, paused and off-page");
                var host = (ContentControl)main.FindName("PageHost")!;
                foreach (var (key,section) in new[] {
                    (System.Windows.Input.Key.D3, "AnalyticsNav"), (System.Windows.Input.Key.D4, "GameShortcut"),
                    (System.Windows.Input.Key.D5, "SettingsNav"), (System.Windows.Input.Key.F, "HistoryNav"),
                    (System.Windows.Input.Key.D1, "HomeNav") })
                {
                    var binding = main.InputBindings.OfType<System.Windows.Input.KeyBinding>().Single(b => b.Key == key);
                    ((System.Windows.Input.RoutedCommand)binding.Command).Execute(null, main);
                    await Task.Delay(260);
                    Assert((string?)((Button)main.FindName(section)!).Tag == "active", "Shortcut " + key);
                    Assert((host.Content is Grid) == (section != "HomeNav"), "Hosted section " + section);
                    if (section == "SettingsNav" && Environment.GetEnvironmentVariable("EXITECHO_ISOLATED_SETTINGS") == "1")
                    {
                        var settings = (Window)typeof(App).GetField("_settingsWindow",BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!;
                        var combo = (ComboBox)settings.FindName("MotionCombo")!;
                        Assert(combo.SelectedIndex == 0, "Default mode");
                        foreach (var index in new[] {1,2,0})
                        {
                            combo.SelectedIndex = index;
                            var file = Path.Combine(repo,"data","ExitEcho","settings.json");
                            Assert(File.Exists(file), "Missing settings file");
                            {
                                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                                Assert(doc.RootElement.GetProperty("Motion").GetString() == new[] {"auto","eco","full"}[index], "Persist selection");
                            }
                        }
                    }
                    Assert(!app.Windows.OfType<Window>().Any(w => w != main && w.IsVisible), "Extra window " + section);
                }
                Console.WriteLine("PASS: hosted sections, keyboard navigation and search shortcut");
                Console.WriteLine($"PASS: MainWindow bounds, RU/EN, Dark/Light, 0/1/5 ignored rules, open/closed, minimum size; system DPI {VisualTreeHelper.GetDpi(main).PixelsPerInchY / 96:0.##}x");

                bool IsPaused() => (bool)typeof(App).GetProperty("IsPaused", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!;

                void CheckGeometry(string scenario, bool expanded)
                {
                    var viewport = Bounds(content, main);
                    var button = Bounds(pause, main);
                    var window = new Rect(0, 0, main.ActualWidth, main.ActualHeight);
                    Assert(!viewport.IntersectsWith(button), scenario + ": ignored area intersects Pause");
                    Assert(viewport.Left >= button.Right + 8, scenario + ": gap to Pause is below 8 DIP");
                    Assert(window.Contains(button), scenario + ": Pause is outside visible window");
                    if (!scenario.EndsWith("/opening", StringComparison.Ordinal))
                        Assert(window.Contains(viewport), scenario + ": ignored area is outside visible window");
                    Assert(Math.Abs(Bounds(recent, main).Top + ((ScrollViewer)main.FindName("MainContent")!).VerticalOffset - fixedRecentTop) < 1, scenario + ": central content jumped");
                    if (expanded && ignored.Count == 0 && !scenario.EndsWith("/opening", StringComparison.Ordinal))
                    {
                        var emptyText = Bounds((FrameworkElement)main.FindName("EmptyState")!, main);
                        Assert(viewport.Bottom + 0.5 >= emptyText.Bottom, scenario + ": localized empty text is clipped");
                    }
                    if (expanded)
                        Assert(main.ActualHeight >= main.MinHeight - 1, scenario + ": window is below expanded minimum");
                }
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

    private static Rect Bounds(FrameworkElement element, Visual ancestor) =>
        element.TransformToAncestor(ancestor).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

    private static T? FindParent<T>(DependencyObject child) where T : DependencyObject
    {
        for (var parent = VisualTreeHelper.GetParent(child); parent is not null; parent = VisualTreeHelper.GetParent(parent))
            if (parent is T found) return found;
        return null;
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
