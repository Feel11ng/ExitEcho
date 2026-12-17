using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;

namespace ExitEcho.App;

internal static class MotionTiming
{
    internal const int FeedbackMs = 100;
    internal const int StateMs = 200;
    internal const int LayoutMs = 260;
}

public sealed class MotionPreferences : INotifyPropertyChanged
{
    public static MotionPreferences Current { get; } = new();

    public static readonly DependencyProperty EnabledForControlProperty = DependencyProperty.RegisterAttached(
        "EnabledForControl", typeof(bool), typeof(MotionPreferences), new PropertyMetadata(true));

    public static bool GetEnabledForControl(DependencyObject element) =>
        (bool)element.GetValue(EnabledForControlProperty);

    public static void SetEnabledForControl(DependencyObject element, bool value) =>
        element.SetValue(EnabledForControlProperty, value);

    [DllImport("ExitEcho.Motion.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]
    private static extern int HasHardwareAdapter();

    // A missing probe is different from a confirmed software adapter.
    private static readonly Lazy<bool?> Hardware = new(() =>
    {
        try { return HasHardwareAdapter() switch { 1 => true, 0 => false, _ => (bool?)null }; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { return null; }
    });

    internal static bool SoftwareAdapter => Hardware.Value == false;

    private static bool DetectEconomy()
    {
        if (Environment.ProcessorCount <= 2 || GC.GetGCMemoryInfo().TotalAvailableMemoryBytes <= 4L * 1024 * 1024 * 1024 ||
            SystemParameters.IsRemoteSession || (System.Windows.Media.RenderCapability.Tier >> 16) < 2)
            return true;
        return Hardware.Value != true;
    }

    private readonly Lazy<bool> _economy = new(DetectEconomy);
    internal bool AutoEconomy => _economy.Value;
    internal string Mode { get; private set; } = "auto";
    public bool Enabled => SystemParameters.ClientAreaAnimation &&
        (Mode == "full" || (Mode == "auto" && !AutoEconomy));

    internal void SetMode(string mode)
    {
        mode = mode is "eco" or "full" ? mode : "auto";
        if (Mode == mode) return;
        Mode = mode;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private MotionPreferences()
    {
        SystemParameters.StaticPropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled)));
        };
    }
}
