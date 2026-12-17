using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ExitEcho.App.Localization;

namespace ExitEcho.App;

internal static class InteractionMotion
{
    internal static bool Allowed(FrameworkElement element) => MotionPreferences.Current.Enabled &&
        element.IsVisible && Window.GetWindow(element) is { WindowState: not WindowState.Minimized };

    internal static DoubleAnimation Move(double from, double to, int ms) =>
        new(from,to,TimeSpan.FromMilliseconds(ms))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

    private static readonly DependencyProperty Value = DependencyProperty.RegisterAttached(
        "Value", typeof(double), typeof(InteractionMotion),
        new PropertyMetadata(0d, (obj,args) => Render((TextBlock)obj,(double)args.NewValue)));
    private static readonly DependencyProperty Formatter = DependencyProperty.RegisterAttached(
        "Formatter", typeof(Func<long,string>), typeof(InteractionMotion));

    private static void Render(TextBlock label, double value)
    {
        long n = (long)Math.Round(value);
        label.Text = label.GetValue(Formatter) is Func<long,string> format ? format(n) : n.ToString(Loc.Culture);
    }

    internal static void Count(TextBlock label, long number, Func<long,string>? format = null)
    {
        double current = (double)label.GetValue(Value);
        label.SetValue(Formatter, format);
        label.BeginAnimation(Value,null);
        label.SetValue(Value,(double)number);
        Render(label,number);
        if (Allowed(label) && current != number)
            label.BeginAnimation(Value,Move(current,number,360));
    }

    internal static void Shift(TranslateTransform offset, double target, bool animate)
    {
        double current = offset.Y;
        offset.BeginAnimation(TranslateTransform.YProperty,null);
        offset.Y = target;
        if (animate && current != target)
            offset.BeginAnimation(TranslateTransform.YProperty,Move(current,target,255));
    }

    internal static void Toggle(object sender, RoutedEventArgs args)
    {
        var toggle = (ToggleButton)sender;
        if (toggle.Template?.FindName("ToggleThumb",toggle) is not FrameworkElement thumb ||
            toggle.Template.FindName("ActiveTrack",toggle) is not Border track) return;
        bool active = toggle.IsChecked == true;
        var transform = (TranslateTransform)thumb.RenderTransform;
        if (transform.IsFrozen) thumb.RenderTransform = transform = transform.Clone();
        double x = transform.X, alpha = track.Opacity;
        transform.BeginAnimation(TranslateTransform.XProperty,null);
        track.BeginAnimation(UIElement.OpacityProperty,null);
        transform.X = active ? 18 : 0;
        track.Opacity = active ? 1 : 0;
        if (args.RoutedEvent == FrameworkElement.LoadedEvent || !Allowed(toggle)) return;
        transform.BeginAnimation(TranslateTransform.XProperty,Move(x,transform.X,225));
        track.BeginAnimation(UIElement.OpacityProperty,Move(alpha,track.Opacity,190));
    }
}
