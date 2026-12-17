using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ExitEcho.Core;

public sealed record UsagePoint(DateTimeOffset Time, double? Cpu, double? Ram, double? Gpu,
    double? Io, double? Disk, double? Network, int? Tcp, int Count);

public sealed partial class PassiveMonitor
{
    public static long? CurrentMemory(LeftoverProcess process) => Measure(process)?.Ram;

    internal readonly record struct Totals(long Cpu, ulong? Io, long Ram);
    internal static Totals? Measure(LeftoverProcess item)
    {
        var handle = OpenProcess(Query, false, item.Pid);
        if (handle == 0) return null;
        try
        {
            if (!GetProcessTimes(handle, out var created, out var exited, out var kernel, out var user) ||
                exited != 0 || Identity(item.Pid, DateTime.FromFileTimeUtc(created).Ticks) != Identity(item.Pid, item.StartUtcTicks) ||
                !K32GetProcessMemoryInfo(handle, out var info, (uint)Marshal.SizeOf<Memory>())) return null;
            return new(kernel + user, GetProcessIoCounters(handle, out var io) ? io.ReadBytes + io.WriteBytes : null,
                (long)info.WorkingSet);
        }
        finally { CloseHandle(handle); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Memory
    {
        public uint Size, Faults;
        public nuint Peak, WorkingSet, PagedPeak, Paged, NonPagedPeak, NonPaged, Page, PagePeak;
    }
    [DllImport("kernel32")] private static extern bool K32GetProcessMemoryInfo(nint process, out Memory info, uint size);
}

// One query for all groups. No counter is open while the monitor has no samples to collect.
public sealed class ResourceMeter : IDisposable
{
    private nint _query, _machineQuery, _gpu, _disk, _network, _cpu, _ram;
    private readonly Dictionary<(int, long), PassiveMonitor.Totals> _previous = [];
    private long _last;
    private readonly double? _totalMb;

    public ResourceMeter()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref status)) _totalMb = status.Total / 1e6;
        if (PdhOpenQueryW(null, 0, out _query) != 0) { _query = 0; return; }
        _gpu = Add(_query, @"\GPU Engine(*)\Utilization Percentage");
    }

    private static nint Add(nint query, string path) =>
        PdhAddEnglishCounterW(query, path, 0, out var handle) == 0 ? handle : 0;

    private void CloseMachineQuery()
    {
        if (_machineQuery != 0) PdhCloseQuery(_machineQuery);
        _machineQuery = _cpu = _ram = _disk = _network = 0;
    }

    private bool CollectMachine(bool include)
    {
        if (!include || _query == 0)
        {
            CloseMachineQuery();
            return false;
        }
        if (_machineQuery == 0)
        {
            if (PdhOpenQueryW(null, 0, out var query) != 0) return false;
            _machineQuery = query;
            _cpu = Add(query, @"\Processor(_Total)\% Processor Time");
            _ram = Add(query, @"\Memory\Available Bytes");
            _disk = Add(query, @"\PhysicalDisk(_Total)\Disk Bytes/sec");
            _network = Add(query, @"\Network Interface(*)\Bytes Total/sec");
        }
        return PdhCollectQueryData(_machineQuery) == 0;
    }

    public void Dispose()
    {
        CloseMachineQuery();
        if (_query != 0) PdhCloseQuery(_query);
        _query = 0;
    }

    public (UsagePoint Machine, Dictionary<Guid,UsagePoint> Groups) Sample(
        IReadOnlyDictionary<Guid, IReadOnlyList<LeftoverProcess>> groups, bool includeMachine = true)
    {
        var stamp = Stopwatch.GetTimestamp();
        var elapsed = _last == 0 ? 0 : Stopwatch.GetElapsedTime(_last, stamp).TotalSeconds;
        _last = stamp;
        var now = DateTimeOffset.Now;
        var ok = _query != 0 && PdhCollectQueryData(_query) == 0;
        _activeGpu.Clear();
        bool gpuAvailable = ok && ReadCounter(_gpu, gpu: true) != null;
        bool machineAvailable = CollectMachine(includeMachine);
        double? Value(nint counter) => machineAvailable ? ReadCounter(counter) : null;
        var machine = new UsagePoint(now, Value(_cpu), _totalMb - Value(_ram) / 1e6,
            includeMachine && gpuAvailable ? GpuLoad(null) : null, null, Value(_disk) / 1e6,
            machineAvailable ? ReadCounter(_network, sum: true) / 1e6 : null, null, 0);
        var connections = groups.Count > 0 ? TcpCounts() : null;
        var result = new Dictionary<Guid, UsagePoint>();
        var next = new Dictionary<(int, long), PassiveMonitor.Totals>();
        foreach (var (id, items) in groups)
        {
            var pids = new HashSet<int>();
            long ram = 0;
            double? cpu = elapsed > 0 && elapsed < 10 ? 0 : null, io = cpu;
            foreach (var item in items)
            {
                var key = (item.Pid, item.StartUtcTicks);
                if (!next.TryGetValue(key, out var totals))
                {
                    if (PassiveMonitor.Measure(item) is not { } current) continue;
                    next[key] = totals = current;
                }
                if (!pids.Add(item.Pid)) continue;
                ram += totals.Ram;
                if (!_previous.TryGetValue(key, out var old) || elapsed <= 0)
                { cpu = io = null; continue; }
                cpu += Math.Max(0, totals.Cpu - old.Cpu) / (elapsed * TimeSpan.TicksPerSecond * Environment.ProcessorCount) * 100;
                io += old.Io is ulong a && totals.Io is ulong b && b >= a ? (b - a) / elapsed / 1e6 : null;
            }
            if (pids.Count == 0) continue;
            result[id] = new(now, cpu is double c ? Math.Min(100,c) : null, ram / 1e6, gpuAvailable ? GpuLoad(pids) : null,
                io, null, null, connections == null ? null : pids.Sum(p => connections.GetValueOrDefault(p)), pids.Count);
        }
        _previous.Clear();
        foreach (var pair in next) _previous.Add(pair.Key, pair.Value);
        return (machine, result);
    }

    private readonly List<(int Pid, string Engine, double Value)> _activeGpu = [];
    private readonly Dictionary<string, double> _engines = new(StringComparer.Ordinal);

    // Instances with a zero reading contribute nothing to any engine total.
    private double GpuLoad(HashSet<int>? pids)
    {
        _engines.Clear();
        double maximum = 0;
        foreach (var (pid, engine, value) in _activeGpu)
        {
            if (pids != null && !pids.Contains(pid)) continue;
            var total = _engines.GetValueOrDefault(engine) + value;
            _engines[engine] = total;
            maximum = Math.Max(maximum, total);
        }
        return Math.Min(100, maximum);
    }

    // PDH returns an array and its UTF-16 names in the same caller-owned buffer.
    // Keep the buffer pinned until parsing finishes. Never retain a pointer beyond the call.
    private double? ReadCounter(nint counter, bool sum = false, bool gpu = false)
    {
        if (counter == 0) return null;
        const uint format = 0x200 | 0x8000;
        uint size = 0;
        PdhGetFormattedCounterArrayW(counter, format, ref size, out _, 0);
        if (size == 0 || size > 16777216) return null;
        var bytes = System.Buffers.ArrayPool<byte>.Shared.Rent((int)size);
        GCHandle pin = default;
        try
        {
            pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            var buffer = pin.AddrOfPinnedObject();
            if (PdhGetFormattedCounterArrayW(counter, format, ref size, out var count, buffer) != 0 ||
                size > bytes.Length || count == 0) return null;
            var data = bytes.AsSpan(0, (int)size);
            var rows = MemoryMarshal.Cast<byte, CounterItem>(data);
            if (count > rows.Length) return null;
            double? result = null;
            foreach (ref readonly var entry in rows[..(int)count])
            {
                if (entry.Status > 1 || !double.IsFinite(entry.Value) || entry.Value < 0) continue;
                if (!gpu && !sum) return entry.Value;
                result = (result ?? 0) + entry.Value;
                if (!gpu || entry.Value == 0) continue;
                long offset = entry.Name - buffer;
                if (offset < 0 || offset >= size || offset % 2 != 0) continue;
                var text = MemoryMarshal.Cast<byte, char>(data[(int)offset..]);
                int end = text.IndexOf('\0');
                if (end > 0) AddGpuReading(text[..end], entry.Value);
            }
            return result;
        }
        finally
        {
            if (pin.IsAllocated) pin.Free();
            System.Buffers.ArrayPool<byte>.Shared.Return(bytes);
        }
    }

    private void AddGpuReading(ReadOnlySpan<char> name, double value)
    {
        int cut = name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
        if (cut < 5 || !int.TryParse(name[4..cut], out var pid)) return;
        _activeGpu.Add((pid, name[cut..].ToString(), value));
    }

    // Count established IPv4 and IPv6 sockets. Neither addresses nor ports leave the native buffer.
    private static Dictionary<int,int>? TcpCounts()
    {
        var result = new Dictionary<int,int>();
        foreach (int family in new[] { 2, 23 })
        {
            int length = 0;
            GetExtendedTcpTable(0, ref length, false, family, 5, 0);
            if (length < 4 || length > 16777216) return null;
            var memory = Marshal.AllocHGlobal(length);
            try
            {
                if (GetExtendedTcpTable(memory, ref length, false, family, 5, 0) != 0) return null;
                int size = family == 2 ? 24 : 56;
                int count = Marshal.ReadInt32(memory);
                if (count > (length - 4) / size) return null;
                for (int i = 0; i < count; i++)
                {
                    var row = memory + 4 + i * size;
                    if (Marshal.ReadInt32(row, family == 2 ? 0 : 48) != 5) continue;
                    var pid = Marshal.ReadInt32(row, size - 4);
                    result[pid] = result.GetValueOrDefault(pid) + 1;
                }
            }
            finally { Marshal.FreeHGlobal(memory); }
        }
        return result;
    }

    [StructLayout(LayoutKind.Sequential)] private struct CounterItem { public nint Name; public uint Status; public double Value; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong Total, Available, TotalPage, FreePage, Virtual, FreeVirtual, Extended;
    }
    [DllImport("kernel32")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("iphlpapi")] private static extern uint GetExtendedTcpTable(nint buffer, ref int length, bool order, int family, int table, uint reserved);
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, nuint data, out nint query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(nint query, string path, nuint data, out nint counter);
    [DllImport("pdh")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh")] private static extern uint PdhCloseQuery(nint query);
    [DllImport("pdh")] private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, nint buffer);
}
