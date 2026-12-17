// Test double only. Run in the disposable fixture created by Test-Retry.ps1.
var dir = AppContext.BaseDirectory;
if (args is not ["check"] || !File.Exists(Path.Combine(dir,"scenario"))) return 2;
var mode = File.ReadAllText(Path.Combine(dir,"scenario")).Trim();
var log = Path.Combine(dir,"calls");
File.AppendAllText(log, Environment.TickCount64 + Environment.NewLine);
if (mode == "recover" && File.ReadAllLines(log).Length > 1) return 0;
File.WriteAllText(Path.Combine(dir,"error.txt"), mode == "invalid" ? "CryptographicException" : "TaskCanceledException");
return 1;
