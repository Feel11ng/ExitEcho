using System.Diagnostics;
using ExitEcho.Core;

internal static class Program
{
    static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
        Console.WriteLine("PASS " + description);
    }

    static Process Launch(string mode) => Process.Start(new ProcessStartInfo(Environment.ProcessPath!, mode)
    {
        UseShellExecute = false, CreateNoWindow = true,
        RedirectStandardInput = true, RedirectStandardOutput = true
    })!;

    [STAThread]
    static async Task Main(string[] args)
    {
        if (args is ["idle"]) { await Task.Delay(60000); return; }
        if (args is ["writer"])
        {
            Console.WriteLine("ready");
            await Console.In.ReadLineAsync();
            var tmp = Path.GetTempFileName();
            try { File.WriteAllBytes(tmp, new byte[4096]); }
            finally { File.Delete(tmp); }
            Console.WriteLine("written");
            await Task.Delay(30000);
            return;
        }
        if (args is ["window"])
        {
            using var form = new Form { Text = "ExitEcho QA", Width = 210, Height = 85, ShowInTaskbar = false };
            form.Shown += async (_, _) =>
            {
                Console.WriteLine("ready");
                while (await Task.Run(Console.ReadLine) is string line)
                {
                    if (line == "child")
                    {
                        using var helper = Launch("idle");
                        Console.WriteLine(helper.Id);
                        continue;
                    }
                    if (line == "exit") { form.Close(); return; }
                    if (line == "hide") form.Hide();
                    if (line == "show") form.Show();
                    if (line == "io")
                    {
                        var path = Path.GetTempFileName();
                        try { File.WriteAllBytes(path, new byte[2500000]); }
                        finally { File.Delete(path); }
                    }
                    Console.WriteLine("ok");
                }
                form.Close();
            };
            Application.Run(form);
            return;
        }
        if (args is ["watch", var pid, ..])
        {
            using var fixture = Process.GetProcessById(int.Parse(args.Length > 2 ? args[2] : pid));
            if (fixture.MainModule?.FileName != Environment.ProcessPath) throw new Exception("Not a QA fixture");
            var creation = fixture.StartTime.ToUniversalTime().Ticks;
            using var stop = new CancellationTokenSource(45000);
            var monitor = new PassiveMonitor { NotificationDelaySeconds = 3, WriteToConsole = false };
            LeftoverProcess? target = null;
            LeftoverEvent? detected = null;
            monitor.LeftoversFound += e =>
            {
                int expected = args.Length > 2 ? int.Parse(args[2]) : int.Parse(pid);
                if (e.Processes.FirstOrDefault(x => x.Pid == expected) is not {} p) return;
                if (args.Length > 2 && e.AppName != "MonitorTests") return;
                if (Math.Abs(p.StartUtcTicks - creation) >= TimeSpan.TicksPerMillisecond) return;
                if (p.WorkingSetBytes <= 0 || p.Name != "MonitorTests" ||
                    !string.Equals(p.ImagePath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Unexpected process name, path or memory for the QA fixture");
                detected = e;
                target = p;
                Console.WriteLine($"event {e.RootRunning} {e.ActiveIo}");
            };
            var task = Task.Run(() => monitor.WatchAsync(stop.Token));
            while (await Task.Run(Console.ReadLine) is string cmd)
            {
                if (cmd == "quit") break;
                if (task.IsFaulted) await task;
                if (cmd == "auto" && detected != null && target != null)
                {
                    var rule = RuleKey.For(detected, target)!;
                    var auto = PassiveMonitor.AutoAttempt.Begin(detected, target, rule, stop.Token);
                    if (auto == null) { Console.WriteLine("refused"); continue; }
                    await Task.Delay(TimeSpan.FromSeconds(PassiveMonitor.AutoAttempt.Seconds + 0.1));
                    Console.WriteLine(auto.Execute());
                    continue;
                }
                Console.WriteLine(cmd == "close" && target != null ? PassiveMonitor.EndConfirmed(target) : "ready");
            }
            stop.Cancel();
            try { await task; } catch (OperationCanceledException) {}
            return;
        }

        var temp = Path.Combine(Path.GetTempPath(), $"ExitEcho-{Guid.NewGuid()}.json");
        try
        {
            var key = new RuleKey(@"C:\Apps\app.exe", @"C:\Apps\helper.exe", false);
            var store = new RuleStore(temp);
            Check(!store.Enabled(key) && !File.Exists(temp), "off by default");
            Check(store.Manual([key, key]).Count == 0 && store.Find(key)?.ManualCount == 1, "one count per group");
            Check(store.Manual([key]).Count == 0, "no early suggestion");
            store = new RuleStore(temp);
            Check(store.Manual([key]).Single() == key && !store.Enabled(key), "three manual exits suggest only");
            Check(store.Manual([key]).Count == 0, "no repeated nag");
            store.Set(key, true);
            store = new RuleStore(temp);
            Check(store.Enabled(key), "consent persists");
            Check(!store.Enabled(key with { App = @"D:\Apps\app.exe" }) &&
                  !store.Enabled(key with { Target = @"D:\Apps\helper.exe" }), "both paths scoped");
            store.Set(key, false);
            Check(!new RuleStore(temp).Enabled(key), "disabled persists");
            store.Set(key, null);
            Check(!new RuleStore(temp).Rules.Any(), "delete persists");
            File.WriteAllText(temp, "{bad");
            store = new RuleStore(temp);
            Check(store.Error != null && !store.Enabled(key), "corrupt rules fail closed");
            try { store.Set(key, true); } catch (IOException) {}
            Check(File.ReadAllText(temp) == "{bad", "damaged file preserved");
        }
        finally { File.Delete(temp); }

        using var child = Launch("idle");
        try
        {
            var p = new LeftoverProcess(child.ProcessName, child.Id, child.StartTime.ToUniversalTime().Ticks, 0);
            var tracked = p with { ImagePath = child.MainModule!.FileName };
            var group = new LeftoverEvent("test", [tracked], tracked.ImagePath);
            var rule = RuleKey.For(group, tracked)!;
            Check(RuleKey.For(group, p) == null && RuleKey.For(group with { ExecutablePath = null }, tracked) == null, "unknown paths refused");
            Check(RuleKey.For(group, tracked with { Name="steamwebhelper" }) == null &&
                  RuleKey.For(group, tracked with { Name="steam" }) == null, "shared launchers protected even outside game mode");
            foreach (var path in new[] { @"\\server\share\app.exe", @"C:\Apps\..\Windows\app.exe",
                @"C:\Apps\app.exe:alt.exe", @"C:\Apps\sub\..\app.exe", Path.Combine(Environment.SystemDirectory,"cmd.exe") })
                Check(RuleKey.For(group,tracked with { ImagePath=path }) == null, "unsafe rule path refused");
            using var reopened = new CancellationTokenSource();
            var reopenAttempt = PassiveMonitor.AutoAttempt.Begin(group with { Reopened=reopened.Token },tracked,rule,default)!;
            reopened.Cancel();
            Check(reopenAttempt.Cancelled && !reopenAttempt.Execute() && !child.HasExited, "reopen cancels pending action");
            Check(PassiveMonitor.AutoAttempt.Begin(group with { ActiveIo = true }, tracked, rule, default) == null, "busy refused");
            Check(PassiveMonitor.AutoAttempt.Begin(group with { RootRunning = true }, tracked, rule, default) == null, "live parent refused");
            using var cancel = new CancellationTokenSource();
            var pending = PassiveMonitor.AutoAttempt.Begin(group, tracked, rule, cancel.Token)!;
            Check(!pending.Execute() && !child.HasExited, "cannot skip countdown");
            cancel.Cancel();
            Check(pending.Cancelled && !pending.Execute() && !child.HasExited, "cancel prevents action");
            Check(!PassiveMonitor.EndConfirmed(p with { StartUtcTicks = p.StartUtcTicks - 20000 }), "stale PID");
            Check(!PassiveMonitor.EndConfirmed(p with { Name = "wrong" }), "name mismatch");
            Check(!PassiveMonitor.EndConfirmed(p with { Name = "lsass" }), "protected name");
            Check(!PassiveMonitor.EndConfirmed(p with { Pid = Environment.ProcessId }), "self");
            Check(!child.HasExited && PassiveMonitor.EndConfirmed(p) && child.WaitForExit(2000), "confirmed windowless test child");
            Check(!PassiveMonitor.EndConfirmed(p), "already exited");
        }
        finally { if (!child.HasExited) child.Kill(); }
        if (args is ["guards"]) return;

        static async Task<string?> Reply(Process proc, string? cmd = null)
        {
            if (cmd != null) await proc.StandardInput.WriteLineAsync(cmd);
            return await proc.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(16));
        }
        using (var writer = Launch("writer"))
        {
            try
            {
                Check(await Reply(writer) == "ready", "writer ready");
                var process = new LeftoverProcess(writer.ProcessName, writer.Id,
                    writer.StartTime.ToUniversalTime().Ticks, 0) { ImagePath = writer.MainModule!.FileName };
                var group = new LeftoverEvent("writer", [process], process.ImagePath);
                var attempt = PassiveMonitor.AutoAttempt.Begin(group, process, RuleKey.For(group, process)!, default);
                Check(attempt != null && await Reply(writer, "write") == "written", "I/O during countdown");
                await Task.Delay(10200);
                Check(!attempt!.Execute() && !writer.HasExited, "active writer protected at deadline");
            }
            finally { if (!writer.HasExited) writer.Kill(); }
        }
        using (var parent = Launch("window"))
        {
            try
            {
                Check(await Reply(parent) == "ready", "parent window");
                using var helper = Process.GetProcessById(int.Parse((await Reply(parent, "child"))!));
                try
                {
                    using var observer = Launch($"watch {parent.Id} {helper.Id}");
                    try
                    {
                        await Task.Delay(2500);
                        await parent.StandardInput.WriteLineAsync("exit");
                        Check(parent.WaitForExit(3000), "parent exit");
                        Check(await Reply(observer) == "event False False", "surviving child attributed to exited parent");
                        Check(await Reply(observer, "auto") == "True" && helper.WaitForExit(2000), "rule ended only orphaned QA child after countdown");
                        await observer.StandardInput.WriteLineAsync("quit");
                        Check(observer.WaitForExit(4000) && observer.ExitCode == 0, "observer stopped");
                    }
                    finally { if (!observer.HasExited) observer.Kill(); }
                }
                finally { if (!helper.HasExited) helper.Kill(); }
            }
            finally { if (!parent.HasExited) parent.Kill(); }
        }

        using var host = Launch("window");
        try
        {
            Check(await Reply(host) == "ready", "window ready");
            using var watcher = Launch("watch " + host.Id);
            try
            {
                await Task.Delay(2500);
                await Reply(host, "hide");
                await Task.Delay(1200);
                await Reply(host, "show");
                await Task.Delay(2600);
                Check(await Reply(watcher, "ping") == "ready", "brief hide cancelled");
                await Reply(host, "hide");
                Check(await Reply(watcher) == "event True False", "pre-existing app detected");
                await Reply(host, "show");
                await Task.Delay(1200);
                Check(await Reply(watcher, "close") == "False" && !host.HasExited, "reopened window protected");
                await Reply(host, "hide");
                var timer = Stopwatch.StartNew();
                await Task.Delay(1200);
                await Reply(host, "io");
                Check(await Reply(watcher) == "event True True" && timer.Elapsed.TotalSeconds >= 7.9, "repeat hide with I/O grace");
                Check(await Reply(watcher, "close") == "True" && host.WaitForExit(2000) && host.ExitCode == 0, "graceful exit");
                await watcher.StandardInput.WriteLineAsync("quit");
                Check(watcher.WaitForExit(4000) && watcher.ExitCode == 0, "monitor cancellation");
            }
            finally { if (!watcher.HasExited) watcher.Kill(); }
        }
        finally { if (!host.HasExited) host.Kill(); }
    }
}

