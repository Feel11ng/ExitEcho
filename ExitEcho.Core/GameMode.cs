namespace ExitEcho.Core;

public sealed class GameOptions(bool enabled, IEnumerable<string> games)
{
    public bool Enabled { get; } = enabled;
    private readonly HashSet<string> _games = new(games, StringComparer.OrdinalIgnoreCase);
    private static readonly string[] Libraries = [@"\steamapps\common\", @"\Epic Games\", @"\XboxGames\", @"\GOG Galaxy\Games\", @"\Ubisoft Game Launcher\games\"];
    private static readonly HashSet<string> Launchers = new(StringComparer.OrdinalIgnoreCase)
    {
        "steam", "EpicGamesLauncher", "GalaxyClient", "Battle.net", "EADesktop", "Origin",
        "UbisoftConnect", "upc", "RiotClientServices", "RockstarGamesLauncher", "Playnite.Desktop"
    };
    private static readonly HashSet<string> Helpers = new(StringComparer.OrdinalIgnoreCase)
    {
        "steamwebhelper", "GameOverlayUI", "EpicWebHelper", "GalaxyClient Helper",
        "Battle.net Helper", "EACefSubProcess", "UbisoftGameLauncherWebCore", "RiotClientUx", "RiotClientUxRender"
    };

    internal static bool Launcher(string name) => Launchers.Contains(name);
    internal static bool Assistant(string name) => Helpers.Contains(name);
    public bool Recognizes(string? image)
    {
        if (!Enabled || string.IsNullOrEmpty(image) || !image.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
        var name = Path.GetFileNameWithoutExtension(image);
        if (Launcher(name) || Assistant(name)) return false;
        if (_games.Contains(image)) return true;
        if (name.Contains("unins", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("setup", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("crash", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("launcher", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("helper", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("redist", StringComparison.OrdinalIgnoreCase)) return false;
        return Libraries.Any(path => image.Contains(path,StringComparison.OrdinalIgnoreCase));
    }
}

public sealed partial class PassiveMonitor
{
    private volatile GameOptions _games = new(false, []);
    public GameOptions Games { get => _games; set => _games = value; }
    public event Action<bool>? PlayingChanged;
    private bool _playing;

    // Capture ancestry while the game is visible. A name match alone never links a launcher.
    private static string Stem(string name) => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    private string? ParentOf(ProcessId id)
    {
        if (!_known.TryGetValue(id, out var item)) return null;
        var parent = FindParent(id, item.Start.ParentPid);
        return parent == null ? null : Stem(parent.Start.Name);
    }

    private ProcessId? FindLauncher(ProcessId game)
    {
        var current = game;
        for (int i = 0; i < 12 && _known.TryGetValue(current, out var record); i++)
        {
            var parent = FindParent(current, record.Start.ParentPid);
            if (parent == null || parent.Start.Id == current) break;
            current = parent.Start.Id;
            if (GameOptions.Launcher(Stem(parent.Start.Name)) &&
                NativeIdentity(current.Pid) == current) return current;
        }
        return null;
    }

    private void UpdateGames(Dictionary<ProcessId,nint> windows)
    {
        var options = Games;
        bool playing = false;
        foreach (var app in _sessions)
        {
            if (app.Options != options)
            {
                app.Options = options;
                app.Game = options.Recognizes(app.ExecutablePath);
                app.Launcher = null;
                app.NextLookup = 0;
            }
            if (!app.Game || !windows.ContainsKey(app.Root)) continue;
            playing = true;
            if (app.Launcher == null && Environment.TickCount64 >= app.NextLookup)
            {
                app.Launcher = FindLauncher(app.Root);
                app.NextLookup = Environment.TickCount64 + 5000;
            }
        }
        if (_playing == playing) return;
        _playing = playing;
        PlayingChanged?.Invoke(playing);
    }

    private void IncludeLauncher(AppSession app, List<LeftoverProcess> survivors)
    {
        if (!app.Game || app.Launcher is not { } id || NativeIdentity(id.Pid) != id ||
            !TryGetLiveProcess(id, out var name, out var ram, out var imagePath) || name == null || !GameOptions.Launcher(name)) return;
        survivors.Add(new LeftoverProcess(name, id.Pid, id.StartUtcTicks, ram)
        { ImagePath = imagePath, SharedLauncher = true });
        // Only named helpers whose actual parent matches the captured launcher.
        foreach (var p in _known.Values)
        {
            var helper = p.Start.Id;
            if (p.Start.ParentPid != id.Pid || helper.StartUtcTicks < id.StartUtcTicks || p.StoppedUtcTicks != null ||
                !GameOptions.Assistant(Stem(p.Start.Name)) ||
                !TryGetLiveProcess(helper, out var child, out var bytes, out var childPath) || child == null || !GameOptions.Assistant(child)) continue;
            survivors.Add(new LeftoverProcess(child, helper.Pid, helper.StartUtcTicks, bytes)
            { ImagePath = childPath, SharedLauncher = true, ParentName = name });
        }
    }
}
