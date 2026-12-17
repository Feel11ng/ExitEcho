using System.Text.Json;

namespace ExitEcho.Core;

public sealed record RuleKey(string App, string Target, bool Root)
{
    public static RuleKey? For(LeftoverEvent app, LeftoverProcess process)
    {
        if (process.SharedLauncher || GameOptions.Launcher(process.Name) || GameOptions.Assistant(process.Name) ||
            app.ExecutablePath is not string source || process.ImagePath is not string target ||
            (process.IsRoot ? process.PreviousWindow == 0 : process.PreviousWindow != 0)) return null;
        var key = new RuleKey(source, target, process.IsRoot);
        return key.Valid ? key : null;
    }

    internal bool Valid => SafePath(App) && SafePath(Target) && (!Root || App == Target);
    private static bool SafePath(string path) => !string.IsNullOrWhiteSpace(path) &&
        Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\") &&
        path.Length > 3 && path[1] == ':' && path[2] == '\\' && !path.AsSpan(2).Contains(':') &&
        !path.Contains('\0') && string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase) &&
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        !path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\", StringComparison.OrdinalIgnoreCase);
}

public sealed record AutoRule(RuleKey Key, bool Enabled, int ManualCount, bool Configured);

public sealed class RuleStore
{
    private readonly string _file;
    private List<AutoRule> _rules = [];
    public IReadOnlyList<AutoRule> Rules => _rules;
    public string? Error { get; }

    public RuleStore(string file)
    {
        _file = file;
        try
        {
            if (!File.Exists(file)) return;
            var saved = JsonSerializer.Deserialize<List<AutoRule>>(File.ReadAllText(file));
            if (saved == null || saved.Any(r => r?.Key == null || !r.Key.Valid ||
                r.ManualCount is < 0 or > 3 || (!r.Configured && r.Enabled)) ||
                saved.DistinctBy(r => r.Key).Count() != saved.Count)
                throw new JsonException("Invalid rules");
            _rules = saved;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { Error = ex.Message; }
    }

    public AutoRule? Find(RuleKey key) => _rules.FirstOrDefault(r => r.Key == key);
    public bool Enabled(RuleKey key) => Find(key) is { Configured: true, Enabled: true };

    public List<RuleKey> Manual(IEnumerable<RuleKey> keys)
    {
        var next = _rules.ToList();
        var suggest = new List<RuleKey>();
        foreach (var key in keys.Distinct())
        {
            var rule = Find(key) ?? new AutoRule(key, false, 0, false);
            if (!key.Valid || rule.Configured || rule.ManualCount >= 3) continue;
            next.Remove(rule);
            next.Add(rule with { ManualCount = rule.ManualCount + 1 });
            if (rule.ManualCount == 2) suggest.Add(key);
        }
        if (!next.SequenceEqual(_rules)) Commit(next);
        return suggest;
    }

    public void Set(RuleKey key, bool? enabled)
    {
        if (!key.Valid) throw new InvalidDataException();
        var next = _rules.Where(r => r.Key != key).ToList();
        if (enabled is bool value) next.Add(new(key, value, 0, true));
        Commit(next);
    }

    private void Commit(List<AutoRule> next)
    {
        if (Error != null) throw new IOException(Error);
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        var tmp = _file + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(next));
            File.Move(tmp, _file, true);
            _rules = next;
        }
        finally { File.Delete(tmp); }
    }
}

public sealed partial class PassiveMonitor
{
    public sealed class AutoAttempt
    {
        public LeftoverEvent Event { get; }
        public LeftoverProcess Target { get; }
        private readonly ulong _bytes;
        private readonly CancellationToken _token;
        private readonly long _start = Environment.TickCount64;
        public bool Cancelled => _token.IsCancellationRequested || Event.Reopened.IsCancellationRequested;
        public const int Seconds = 10;

        private AutoAttempt(LeftoverEvent app, LeftoverProcess item, ulong bytes, CancellationToken token)
        {
            Event = app;
            Target = item;
            _bytes = bytes;
            _token = token;
        }

        // The user must have a chance to see and cancel the countdown.
        internal static bool DesktopAvailable()
        {
            var desktop = OpenInputDesktop(0, false, 0x0100);
            if (desktop == 0) return false;
            CloseDesktop(desktop);
            return true;
        }

        [System.Runtime.InteropServices.DllImport("user32")]
        private static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
        [System.Runtime.InteropServices.DllImport("user32")]
        private static extern bool CloseDesktop(nint desktop);

        public static AutoAttempt? Begin(LeftoverEvent app, LeftoverProcess item, RuleKey rule, CancellationToken token)
        {
            if (token.IsCancellationRequested || app.Reopened.IsCancellationRequested || app.ActiveIo || !DesktopAvailable() ||
                !app.Processes.Contains(item) || RuleKey.For(app, item) != rule ||
                (item.IsRoot ? item.PreviousWindow == 0 : app.RootRunning || item.PreviousWindow != 0) ||
                SystemNames.Contains(item.Name) || ReadBytes(Identity(item.Pid, item.StartUtcTicks)) is not ulong bytes)
                return null;
            return new(app, item, bytes, token);
        }

        internal bool Ready()
        {
            if (Cancelled || !DesktopAvailable() || Environment.TickCount64 - _start is < Seconds * 1000 or > 30000) return false;
            // Another visible instance may have taken over a background helper.
            foreach (var id in VisibleWindows().Keys)
            {
                if (id.Pid == Target.Pid) return false;
                var path = TryGetExecutablePath(id);
                if (string.Equals(path, Event.ExecutablePath, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(path, Target.ImagePath, StringComparison.OrdinalIgnoreCase)) return false;
            }
            return !Cancelled && ReadBytes(Identity(Target.Pid, Target.StartUtcTicks)) == _bytes;
        }

        public bool Execute() => !Cancelled && End(Target, this);
    }
}
