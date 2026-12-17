using System.Runtime.CompilerServices;
using System.Text;
[assembly: InternalsVisibleTo("ExitEcho")]
namespace ExitEcho.Core;

public sealed partial class PassiveMonitor
{
    internal static bool IsHostImage(int pid, string expected)
    {
        var handle = OpenProcess(Query, false, pid);
        if (handle == 0) return false;
        try { return string.Equals(ReadImagePath(handle), expected, StringComparison.OrdinalIgnoreCase); }
        finally { CloseHandle(handle); }
    }

    // Native reports are hints. Recheck live process identities, memory, windows,
    // paths and game rules here, using the same code as the standalone monitor.
    internal static string ReadHostText(BinaryReader reader)
    {
        int length = reader.ReadInt32();
        if (length is < 0 or > 32768) throw new InvalidDataException();
        var data = reader.ReadBytes(2 * length);
        if (data.Length != length * 2) throw new EndOfStreamException();
        return Encoding.Unicode.GetString(data);
    }

    private static ProcessId HostId(BinaryReader reader) =>
        Identity(reader.ReadInt32(), DateTime.FromFileTimeUtc(reader.ReadInt64()).Ticks);

    private readonly Dictionary<ProcessId,CancellationTokenSource> _nativePending = new();

    internal void NativeExpired(BinaryReader reader)
    {
        // Consumers of the token may still exist. Only drop the monitor's reference.
        _nativePending.Remove(HostId(reader));
    }

    internal void NativeReopen(BinaryReader reader)
    {
        if (!_nativePending.Remove(HostId(reader), out var old)) return;
        old.Cancel();
        old.Dispose();
    }

    internal bool NativePlaying()
    {
        var games = Games;
        if (!games.Enabled) return false;
        foreach (var id in VisibleWindows().Keys)
            if (id.Pid != Environment.ProcessId && games.Recognizes(TryGetExecutablePath(id))) return true;
        return false;
    }

    internal void NativeReport(BinaryReader reader)
    {
        var root = HostId(reader);
        var name = ReadHostText(reader);
        var path = ReadHostText(reader);
        var previous = (nint)reader.ReadInt64();
        bool busy = reader.ReadBoolean();
        int count = reader.ReadInt32();
        if (count is < 0 or > 1000000) throw new InvalidDataException();
        if (SystemNames.Contains(name) || TestInfrastructureNames.Contains(name)) return;
        var app = new AppSession(root, name, path.Length == 0 ? null : path)
        {
            Game = Games.Recognizes(path)
        };
        app.Related.Clear();
        app.Windows[root] = previous;
        var parents = new Dictionary<ProcessId,string>();
        for (int i = 0; i < count; ++i)
        {
            var id = HostId(reader);
            var parent = ReadHostText(reader);
            if (id.Pid == Environment.ProcessId || id.StartUtcTicks < root.StartUtcTicks) continue;
            app.Related.Add(id);
            if (parent.Length > 0) parents[id] = parent;
        }
        _known.Clear();
        if (reader.ReadBoolean())
        {
            var launcher = HostId(reader);
            if (app.Game && launcher.StartUtcTicks <= root.StartUtcTicks) app.Launcher = launcher;
            while (reader.ReadBoolean())
            {
                var helper = HostId(reader);
                _known[helper] = new ProcessRecord(new StartEvent(helper, launcher.Pid, ReadHostText(reader)));
            }
        }
        var visible = VisibleWindows();
        if (visible.ContainsKey(root) || app.Related.Any(visible.ContainsKey)) return;
        PrintSurvivors(app, busy, parents);
        if (app.Pending != null)
        {
            if (_nativePending.Remove(root, out var old)) { old.Cancel(); old.Dispose(); }
            _nativePending[root] = app.Pending;
        }
    }
}
