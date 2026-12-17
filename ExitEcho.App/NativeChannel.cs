using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using ExitEcho.Core;
using Microsoft.Win32.SafeHandles;

namespace ExitEcho.App;

internal static class NativeChannel
{
    internal static bool Packaged => string.Equals(Path.GetFileName(Environment.ProcessPath),
        "ExitEcho.UI.exe", StringComparison.OrdinalIgnoreCase);
    internal static string Launcher => Packaged ? Path.Combine(AppContext.BaseDirectory, "ExitEcho.exe") : Environment.ProcessPath!;
    private static FileStream? _input;
    private static FileStream? _output;
    [DllImport("kernel32")] private static extern nint GetStdHandle(int id);
    [DllImport("kernel32")] private static extern bool GetNamedPipeClientProcessId(nint pipe, out int pid);
    [DllImport("kernel32")] private static extern bool GetNamedPipeServerProcessId(nint pipe, out int pid);

    internal static void Run(string arg)
    {
        if (!Packaged || !int.TryParse(arg, out var pid)) return;
        var input = GetStdHandle(-10);
        var output = GetStdHandle(-11);
        if (!GetNamedPipeClientProcessId(input, out var writer) || writer != pid ||
            !GetNamedPipeServerProcessId(output, out var reader) || reader != pid) return;
        if (!PassiveMonitor.IsHostImage(pid, Launcher)) return;
        using var read = _input = new FileStream(new SafeFileHandle(input, false), FileAccess.Read);
        using var write = _output = new FileStream(new SafeFileHandle(output, false), FileAccess.Write);
        // File I/O and JSON decoding can overlap WPF Application initialization.
        // Language resources are published on the dispatcher only after the join.
        var settings = Task.Run(() =>
        {
            var loaded = SettingsStore.Load();
            Localization.Loc.LoadTrayLanguage(loaded.Language);
            return loaded;
        });
        using var host = new TrayHost(settings);
        TrayEntry.RunView(host, native: true);
    }

    internal static void Send(string value)
    {
        try
        {
            _output!.Write(Encoding.ASCII.GetBytes(value + "\n"));
            _output.Flush();
        }
        catch (IOException) { System.Windows.Application.Current?.Shutdown(); }
    }

    internal static void Read(Action<byte[]> receive, Action disconnected)
    {
        _ = Task.Factory.StartNew(() =>
        {
            try
            {
                using var reader = new BinaryReader(_input!, Encoding.UTF8, true);
                for (;;)
                {
                    int length = reader.ReadInt32();
                    if (length is < 1 or > 16777216) break;
                    byte[] data = reader.ReadBytes(length);
                    if (data.Length != length) break;
                    receive(data);
                }
            }
            catch (IOException) { }
            finally { disconnected(); }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }
}

public partial class App
{
    private int _received;
    private void ListenNative() => NativeChannel.Read(
        bytes => Dispatcher.InvokeAsync(() => OnNative(bytes)),
        () => Dispatcher.InvokeAsync(() => { if (!_exiting) ExitApplication(); }));

    private void OnNative(byte[] message)
    {
        if (_exiting) return;
        ++_received;
        using var stream = new MemoryStream(message, writable: false);
        using var input = new BinaryReader(stream);
        switch ((char)input.ReadByte())
        {
            case 'I':
                _host.SetPaused(input.ReadBoolean());
                RestoreSession(PassiveMonitor.ReadHostText(input));
                RefreshGames();
                break;
            case 'P': _host.SetPaused(true); break;
            case 'R': _host.SetPaused(false); RefreshGames(); break;
            case 'V': RefreshGames(); break;
            case 'E': _activeMonitor?.NativeExpired(input); break;
            case 'C': _activeMonitor?.NativeReopen(input); break;
            case 'F': RefreshGames(); _activeMonitor?.NativeReport(input); break;
            case 'O': OpenMain(); break;
            case 'S': OpenSettings(); break;
            case 'Q':
            case 'D': ExitApplication(); return;
        }
        if (!_sampling && _main == null && _pendingNotifications.Count == 0) ScheduleTrayIdle();
    }

    private void RefreshGames() => SetPlaying(_activeMonitor?.NativePlaying() == true);

    // The host accepts an idle request only if no newer message was sent.
    // The placement and counter live only as long as this tray session.
    private void RequestNativeIdle()
    {
        var state = _eventCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (_lastPlacement is { } p && !p.Bounds.IsEmpty)
            state += FormattableString.Invariant($" {p.Bounds.X:R} {p.Bounds.Y:R} {p.Bounds.Width:R} {p.Bounds.Height:R} {(int)p.State}");
        NativeChannel.Send($"I {_received} {state}");
    }
    private void RestoreSession(string state)
    {
        var parts = state.Split(' ');
        int.TryParse(parts[0], out _eventCount);
        if (parts.Length != 6) return;
        var v = new double[4];
        for (int i = 0; i < 4; i++)
            if (!double.TryParse(parts[i+1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out v[i]) || !double.IsFinite(v[i])) return;
        if (v[2] > 0 && v[3] > 0)
            _lastPlacement = (new Rect(v[0], v[1], v[2], v[3]), parts[5] == "2" ? WindowState.Maximized : WindowState.Normal);
    }
}
