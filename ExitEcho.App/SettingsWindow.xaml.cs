using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ExitEcho.App.Localization;

namespace ExitEcho.App;

public partial class SettingsWindow : Window
{
    private readonly App _app;
    private bool _loading;

    internal SettingsWindow(App app)
    {
        InitializeComponent();
        _app = app;
        SourceInitialized += (_, _) => _app.ApplyWindowTheme(this);
        Loc.LanguageChanged += RefreshLocalization;
        Closed += (_, _) => Loc.LanguageChanged -= RefreshLocalization;
        _loading = true;
        LanguageCombo.Items.Add(new ComboBoxItem { Tag = "system" });
        foreach (var (code, name) in Loc.Languages)
            LanguageCombo.Items.Add(new ComboBoxItem { Tag = code, Content = name });
        foreach (var (id, _) in ThemePalettes.Options)
            ThemeCombo.Items.Add(new ComboBoxItem { Tag = id });
        LanguageCombo.SelectedIndex = Math.Max(0, Loc.Languages.ToList().FindIndex(
            x => x.Code.Equals(app.Settings.Language, StringComparison.OrdinalIgnoreCase)) + 1);
        ThemeCombo.SelectedIndex = Array.FindIndex(ThemePalettes.Options,
            option => option.Id == app.Settings.Theme);
        if (ThemeCombo.SelectedIndex < 0) ThemeCombo.SelectedIndex = 0;
        MotionCombo.SelectedIndex = MotionPreferences.Current.Mode switch { "eco" => 1, "full" => 2, _ => 0 };
        UpdatesToggle.IsChecked = app.Settings.CheckUpdates;
        if (app.CanAutoUpdate)
        {
            AutoUpdateRow.Visibility=Visibility.Visible;
            AutoUpdateToggle.IsChecked=app.AutoUpdateEnabled;
        }
        StartupToggle.IsChecked = SettingsStore.IsStartupEnabled();
        NotificationsToggle.IsChecked = app.Settings.ShowNotifications;
        GameToggle.IsChecked = app.Settings.GameMode;
        UpdateList();
        DelayBox.Text = app.Settings.NotificationDelaySeconds.ToString(CultureInfo.InvariantCulture);
        _loading = false;
        RefreshLocalization();
    }

    private void RefreshLocalization()
    {
        RefreshGameState();
        RefreshRelease();
        VersionText.Text = Loc.Format("Version",
            Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "—");
        ((ComboBoxItem)MotionCombo.Items[0]).Content = Loc.Get("MotionAuto") + " · " +
            Loc.Get(MotionPreferences.Current.AutoEconomy ? "MotionEco" : "MotionFull");
        ((ComboBoxItem)LanguageCombo.Items[0]).Content = Loc.Get("SystemDefault");
        for (var index = 0; index < ThemePalettes.Options.Length; index++)
            ((ComboBoxItem)ThemeCombo.Items[index]).Content = Loc.Get(ThemePalettes.Options[index].LabelKey);
    }

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LanguageCombo.SelectedItem is not ComboBoxItem item)
            return;
        _app.SetLanguage((string)item.Tag);
    }

    private void OnMotionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && MotionCombo.SelectedItem is ComboBoxItem item)
            _app.SetMotion((string)item.Tag);
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && ThemeCombo.SelectedItem is ComboBoxItem item)
            _app.SetTheme((string)item.Tag);
    }

    private void AnimateToggle(object sender, RoutedEventArgs args) => InteractionMotion.Toggle(sender,args);

    private void OnRules(object sender, RoutedEventArgs e) => new RulesWindow(_app, Window.GetWindow(GameToggle) ?? this).ShowDialog();

    internal void RefreshRelease()
    {
        ReleaseLink.Visibility=_app.Available==null ? Visibility.Collapsed : Visibility.Visible;
        ReleaseLink.Content=$"{Loc.Get("TrayOpen")} · GitHub · {_app.Available}";
    }

    private void OnAutoUpdate(object sender, RoutedEventArgs e)
    {
        _app.SetAutoUpdate(AutoUpdateToggle.IsChecked==true);
        AutoUpdateToggle.IsChecked=_app.AutoUpdateEnabled;
    }
    private void OnUpdates(object sender, RoutedEventArgs e) => _app.SetChecks(UpdatesToggle.IsChecked==true);
    private void OnSupport(object sender, RoutedEventArgs e) => OpenSupportPage();

    internal static void OpenSupportPage() =>
        OpenProjectPage("https://github.com/Feel11ng/ExitEcho/blob/main/docs/feelven.md");

    private void OnRelease(object sender, RoutedEventArgs e) => OpenProjectPage(ReleaseCheck.Releases);

    private static void OpenProjectPage(string address)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(address) { UseShellExecute=true }); }
        catch(System.ComponentModel.Win32Exception) { System.Windows.MessageBox.Show(address); }
    }

    private void OnStartupToggle(object sender, RoutedEventArgs e)
    {
        if (!_loading)
            StartupToggle.IsChecked = _app.SetStartup(StartupToggle.IsChecked == true);
    }

    private void OnNotificationsToggle(object sender, RoutedEventArgs e)
    {
        if (!_loading)
            _app.SetNotifications(NotificationsToggle.IsChecked == true);
    }

    private void OnDelayKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitDelay();
            Keyboard.ClearFocus();
        }
    }

    private void OnDelayCommit(object sender, RoutedEventArgs e) => CommitDelay();

    private void CommitDelay()
    {
        if (int.TryParse(DelayBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            && seconds is >= 3 and <= 60)
            _app.SetNotificationDelay(seconds);
        DelayBox.Text = _app.Settings.NotificationDelaySeconds.ToString(CultureInfo.InvariantCulture);
    }

    private void OnManageIgnored(object sender, RoutedEventArgs e) => _app.OpenIgnoredApps();
}
