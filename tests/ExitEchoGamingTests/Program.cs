using System.Diagnostics;
using ExitEcho.Core;

internal static class Program
{
    static void Check(bool success, string label)
    {
        if (!success) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }

    static Process Run(string image, string mode) => Process.Start(new ProcessStartInfo(image, mode)
    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!;

    static async Task<string?> Read(Process p) => await p.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(16));

    [STAThread]
    static async Task Main(string[] args)
    {
        var path = Environment.ProcessPath!;
        var dir = AppContext.BaseDirectory;
        string Exe(string name) => Path.Combine(dir, name + ".exe");
        if (args is ["idle"]) { await Task.Delay(35000); return; }
        if (args is ["game"])
        {
            using var child = Run(Exe("GamingTests"),"idle");
            try
            {
                using var form = new Form { Width = 290, Height = 110, Text = "ExitEcho local game test" };
                form.Shown += async (_,_) =>
                {
                    Console.WriteLine(child.Id);
                    await Task.Run(Console.ReadLine);
                    form.Close();
                };
                Application.Run(form);
            }
            finally { child.Dispose(); }
            return;
        }
        if (args is ["monitor"])
        {
            var monitor = new PassiveMonitor { NotificationDelaySeconds = 3, WriteToConsole = false,
                Games = new GameOptions(true,[Exe("FixtureGame")]) };
            monitor.PlayingChanged += active => Console.WriteLine(active ? "playing" : "stopped");
            monitor.LeftoversFound += evt =>
            {
                if (evt.ExecutablePath != Exe("FixtureGame")) return;
                Console.WriteLine(evt.Game + "|" + string.Join(",",evt.Processes.Select(p => $"{p.Pid}:{p.SharedLauncher}")));
            };
            using var cancel = new CancellationTokenSource(30000);
            var task = Task.Run(() => monitor.WatchAsync(cancel.Token));
            await Task.Run(Console.ReadLine);
            cancel.Cancel();
            try { await task; } catch(OperationCanceledException) {}
            return;
        }
        if (args is ["launcher"])
        {
            using var launcherHelper = Run(Exe("EpicWebHelper"),"idle");
            using var game = Run(Exe("FixtureGame"),"game");
            using var observer = Run(Exe("GamingTests"),"monitor");
            Process? child = null;
            try
            {
                child = Process.GetProcessById(int.Parse((await Read(game))!));
                Check(await Read(observer) == "playing","game detected while visible");
                await Task.Delay(800);
                await game.StandardInput.WriteLineAsync("close");
                Check(game.WaitForExit(3000),"game exits");
                Check(await Read(observer) == "stopped","quiet mode ends");
                var reply = await Read(observer);
                var parts = reply!.Split('|');
                Check(parts[0] == "True", "game event");
                var targets = parts[1].Split(',');
                Check(targets.Contains($"{Environment.ProcessId}:True"),"launcher linked to game");
                Check(targets.Contains($"{launcherHelper.Id}:True"),"launcher helper protected");
                Check(targets.Contains($"{child.Id}:False"),"game helper identified");
                Check(targets.Length == 3, "unrelated processes excluded");
                await observer.StandardInput.WriteLineAsync("quit");
                Check(observer.WaitForExit(3000) && observer.ExitCode == 0,"watcher stopped");
            }
            finally
            {
                foreach (var proc in new[] {child, game, launcherHelper, observer})
                    if (proc != null && !proc.HasExited) proc.Kill();
                child?.Dispose();
            }
            return;
        }

        var games = new GameOptions(true, [@"D:\Games\Demo.exe"]);
        Check(games.Recognizes(@"C:\Steam\steamapps\common\Test\Game.exe"), "Steam folder");
        Check(games.Recognizes(@"D:\Epic Games\Demo\Demo.exe"), "Epic folder");
        Check(games.Recognizes(@"D:\XboxGames\Demo\bin\Test.exe"), "Xbox folder");
        Check(games.Recognizes(@"D:\games\demo.exe") && !games.Recognizes(@"C:\Elsewhere\Demo.exe"), "exact game path");
        Check(!games.Recognizes(@"C:\Epic Games\Demo\CrashHelper.exe") && !games.Recognizes(@"C:\Epic Games\Launcher\EpicGamesLauncher.exe"), "tools excluded");
        Check(!new GameOptions(false,[path]).Recognizes(path), "off switch");
        var target = new LeftoverProcess("launcher",Environment.ProcessId,0,0) { SharedLauncher=true, ImagePath=path };
        Check(RuleKey.For(new LeftoverEvent("game",[target],path), target) == null, "no rule for shared launcher");
        Check(FileReport.Inspect(null).Signature == SignatureState.Unavailable, "missing path");
        Check(FileReport.Inspect(@"\\server\share\game.exe").Signature == SignatureState.Unavailable, "remote path skipped");
        var signed = FileReport.Inspect(Path.Combine(Environment.GetEnvironmentVariable("DOTNET_ROOT") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet"),"dotnet.exe"));
        Console.WriteLine(signed);
        Check(signed.Signature == SignatureState.Verified && signed.Signer?.Contains("Microsoft") == true, "signed executable");
        var unsigned = FileReport.Inspect(path);
        Console.WriteLine(unsigned);
        Check(unsigned.Signature == SignatureState.Missing, "unsigned executable");
        var edited = Path.Combine(dir, Guid.NewGuid() + ".exe");
        try
        {
            var bytes = File.ReadAllBytes(Path.Combine(Environment.GetEnvironmentVariable("DOTNET_ROOT") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet"), "dotnet.exe"));
            bytes[4096] ^= 1;
            File.WriteAllBytes(edited, bytes);
            Check(FileReport.Inspect(edited).Signature == SignatureState.Unverified,"invalid signature not trusted");
        }
        finally { File.Delete(edited); }
        if (args is ["basic"]) return;
        var copies = new List<string>();
        try
        {
            foreach (string name in new[] { "EpicGamesLauncher", "EpicWebHelper", "FixtureGame" })
            {
                File.Copy(path, Exe(name));
                copies.Add(Exe(name));
            }
            using var launcher = Run(Exe("EpicGamesLauncher"), "launcher");
            var log = await launcher.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(40));
            Console.Write(log);
            Check(launcher.WaitForExit(3000) && launcher.ExitCode == 0,"game scenario");
        }
        finally { foreach (var copy in copies) File.Delete(copy); }
    }
}
