using System.Windows;
using ExitEcho.App.Localization;
using ExitEcho.Core;

namespace ExitEcho.App;

public partial class ProcessInfoWindow : Window
{
    internal ProcessInfoWindow(LeftoverEvent app, LeftoverProcess process)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ((App)System.Windows.Application.Current).ApplyWindowTheme(this);
        TitleText.Text = process.Name;
        Stats.Text = Loc.Format("PidValue",process.Pid) + "   ·   " +
            Loc.Format("RamValuePrecise",process.WorkingSetBytes / 1e6) + "   ·   " +
            new DateTime(process.StartUtcTicks,DateTimeKind.Utc).ToLocalTime().ToString("g",Loc.Culture);
        var role = process.SharedLauncher ? (process.LauncherHelper ? "LauncherHelper" : "Launcher")
            : process.IsRoot ? "AppRoot" : "Helper";
        Role.Text = Loc.Get(role);
        Tree.Text = process.SharedLauncher && app.Game && !process.IsRoot
            ? (process.ParentName ?? process.Name) + " → " + app.AppName +
              (process.ParentName == null ? "" : "\n" + process.ParentName + " → " + process.Name)
            : process.IsRoot ? app.AppName : app.AppName + " → " +
              (process.ParentName is { } p && p != app.AppName ? p + " → " : "") + process.Name;
        ImagePath.Text = process.ImagePath ?? "—";
        Description.Text = Publisher.Text = Trust.Text = "…";
        Loaded += async (_, _) =>
        {
            var report = await Task.Run(() => FileReport.Inspect(process.ImagePath));
            if (!IsVisible) return;
            Description.Text = report.Description ?? Loc.Get(role);
            Publisher.Text = report.Company ?? "—";
            Version.Text = report.Version == null ? "" : Loc.Format("Version",report.Version.Split(" @Commit:")[0]);
            Trust.Text = Loc.Get("Sig" + report.Signature);
            Trust.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty,
                report.Signature == SignatureState.Verified ? "SuccessBrush" : "TextBrush");
            Signer.Text = report.Signer ?? "";
            Signer.Visibility = report.Signer == null ? Visibility.Collapsed : Visibility.Visible;
        };
    }
}
