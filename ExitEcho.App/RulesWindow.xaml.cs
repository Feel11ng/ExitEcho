using System.IO;
using System.Windows;
using ExitEcho.App.Localization;
using ExitEcho.Core;
using MessageBox = System.Windows.MessageBox;

namespace ExitEcho.App;

public partial class RulesWindow : Window
{
    private readonly App _app;
    private readonly RuleKey[]? _choices;
    private readonly bool _suggestion;

    internal RulesWindow(App app, Window owner, RuleKey[]? choices = null, bool suggestion = false)
    {
        InitializeComponent();
        Owner = owner;
        _app = app;
        _choices = choices;
        _suggestion = suggestion;
        SourceInitialized += (_, _) => app.ApplyWindowTheme(this);
        Refresh();
    }

    private void Refresh()
    {
        var store = _app.Automation;
        var keys = _choices ?? store.Rules.Where(r => r.Configured).Select(r => r.Key).ToArray();
        Hint.Text = store.Error != null ? Loc.Format("SettingsSaveFailed", store.Error) :
            keys.Length == 0 ? Loc.Get("NoRules") :
            (_suggestion ? Loc.Get("SuggestRule") + "\n" : "") + Loc.Get("RuleHint");
        if (_suggestion && keys.Any(store.Enabled)) Hint.Text = Loc.Get("RuleHint");
        Rows.ItemsSource = store.Error == null ? keys.Select(key => new
        {
            Key = key,
            Title = Path.GetFileName(key.App) + "  →  " + Path.GetFileName(key.Target),
            Paths = key.App == key.Target ? key.App : key.App + "\n" + key.Target,
            Action = Loc.Get(store.Enabled(key) ? "DisableRule" : "EnableRule"),
            CanDelete = store.Find(key)?.Configured == true ? Visibility.Visible : Visibility.Collapsed
        }).ToArray() : null;
    }

    private void Toggle(object sender, RoutedEventArgs e)
    {
        var key = (RuleKey)((FrameworkElement)sender).Tag;
        var enable = !_app.Automation.Enabled(key);
        if (enable && MessageBox.Show(this, key.App + "\n→ " + key.Target + "\n\n" + Loc.Get("RuleHint") +
            "\n\n" + Loc.Get("ForceRisk"), Loc.Get("EnableRule"), MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        Change(key, enable);
    }

    private void Remove(object sender, RoutedEventArgs e) => Change((RuleKey)((FrameworkElement)sender).Tag, null);

    private void Change(RuleKey key, bool? enabled)
    {
        try
        {
            _app.Automation.Set(key, enabled);
            _app.CancelAutomatic();
            Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { MessageBox.Show(this, Loc.Format("SettingsSaveFailed", ex.Message)); }
    }
}
