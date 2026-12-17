using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using ExitEcho.Core;

static void Check(bool success, string name)
{
    if (!success) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}

using var proc = Process.GetCurrentProcess();
using var meter = new ResourceMeter();
var id = Guid.NewGuid();
var staleId = Guid.NewGuid();
var me = new LeftoverProcess(proc.ProcessName, proc.Id, proc.StartTime.ToUniversalTime().Ticks, 0);
var stale = me with { StartUtcTicks = me.StartUtcTicks - TimeSpan.TicksPerSecond };
var groups = new Dictionary<Guid,IReadOnlyList<LeftoverProcess>> { [id] = [me, me], [staleId] = [stale] };
using var server = new TcpListener(IPAddress.Loopback, 0);
server.Start();
using var client = new TcpClient();
client.Connect((IPEndPoint)server.LocalEndpoint);
using var peer = server.AcceptTcpClient();

var first = meter.Sample(groups);
Check(first.Groups[id].Cpu == null && first.Groups[id].Io == null, "rates wait for baseline");
Check(first.Groups[id].Ram > 0 && first.Groups[id].Count == 1, "RAM and unique PID");
Check(!first.Groups.ContainsKey(staleId) && PassiveMonitor.CurrentMemory(stale) == null, "stale PID rejected");
Check(first.Groups[id].Tcp >= 2, "loopback TCP endpoints");
var file = Path.GetTempFileName();
try { File.WriteAllBytes(file, new byte[2000000]); }
finally { File.Delete(file); }
Thread.Sleep(1200);
var work = Stopwatch.StartNew();
while(work.ElapsedMilliseconds < 200) Thread.SpinWait(1000);
var second = meter.Sample(groups);
var point = second.Groups[id];
Console.WriteLine(second.Machine);
Console.WriteLine(point);
Check(point.Cpu is > 0 and <= 100, "CPU response");
Check(point.Io > 0, "I/O response");
Check(point.Disk == null && point.Network == null && second.Machine.Tcp == null, "separate machine and process scope");
Check(second.Machine.Cpu is >= 0 and <= 100 && second.Machine.Ram > 0, "machine CPU and RAM");
Check(second.Machine.Disk is null or >= 0 && second.Machine.Network is null or >= 0, "optional disk and network");
Check(second.Machine.Gpu is null or >= 0 and <= 100 && point.Gpu is null or >= 0 and <= 100, "optional bounded GPU");
Check(JsonSerializer.Deserialize<UsagePoint>(JsonSerializer.Serialize(point)) == point, "saved point roundtrip");
var background = meter.Sample(groups, false);
Check(background.Machine.Cpu == null && background.Machine.Gpu == null && background.Machine.Ram == null, "skip hidden machine charts");
Check(background.Groups[id].Ram > 0 && background.Groups[id].Cpu != null && background.Groups[id].Tcp >= 2, "background tracking");
Check(meter.Sample(groups).Machine.Ram > 0, "restart machine charts");
Check(meter.Sample(new Dictionary<Guid,IReadOnlyList<LeftoverProcess>>()).Groups.Count == 0, "empty desktop");
Check(meter.Sample(groups).Groups[id].Cpu == null, "new baseline after a gap");
