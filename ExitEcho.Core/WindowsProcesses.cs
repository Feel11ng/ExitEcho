using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ExitEcho.Core;

public sealed partial class PassiveMonitor
{
    private const uint Query = 0x1000, Synchronize = 0x100000, Terminate = 1;

    private static ProcessId? NativeIdentity(int pid)
    {
        var handle = OpenProcess(Query, false, pid);
        if (handle == 0) return null;
        try
        {
            return GetProcessTimes(handle, out var time, out _, out _, out _)
                ? Identity(pid, DateTime.FromFileTimeUtc(time).Ticks) : null;
        }
        finally { CloseHandle(handle); }
    }

    private static ulong? ReadBytes(ProcessId id)
    {
        var handle = OpenProcess(Query, false, id.Pid);
        if (handle == 0) return null;
        try
        {
            return GetProcessTimes(handle, out var time, out _, out _, out _) &&
                Identity(id.Pid, DateTime.FromFileTimeUtc(time).Ticks) == id &&
                GetProcessIoCounters(handle, out var io) ? io.ReadBytes + io.WriteBytes : null;
        }
        finally { CloseHandle(handle); }
    }

    // Toolhelp avoids a full WMI query per sample on standard user accounts.
    private void ReadSnapshot()
    {
        var snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == -1) throw new Win32Exception();
        try
        {
            var entry = new Entry { Size = (uint)Marshal.SizeOf<Entry>() };
            if (!Process32FirstW(snapshot, ref entry)) throw new Win32Exception();
            do
            {
                if (NativeIdentity(entry.Pid) is not ProcessId id) continue;
                _incoming.Add(id);
                if (!_observed.Contains(id))
                    _starts.Enqueue(new StartEvent(id, entry.Parent, entry.ImageStem()));
            } while (Process32NextW(snapshot, ref entry));
            if (Marshal.GetLastWin32Error() != 18) throw new Win32Exception();
        }
        finally { CloseHandle(snapshot); }
    }

    // Called after manual confirmation or an explicitly enabled rule. A validated process handle stays open through
    // termination, so PID reuse cannot redirect the operation to another process.
    public static bool EndConfirmed(LeftoverProcess item) => End(item, null);

    private static bool End(LeftoverProcess item, AutoAttempt? automatic)
    {
        if (item.SharedLauncher || item.Pid <= 4 || item.Pid == Environment.ProcessId || SystemNames.Contains(item.Name) ||
            !ProcessIdToSessionId((uint)item.Pid, out var session) || session == 0 ||
            !ProcessIdToSessionId((uint)Environment.ProcessId, out var own) || session != own) return false;

        var handle = OpenProcess(Query | Synchronize, false, item.Pid);
        if (handle == 0) return false;
        try
        {
            if (!Matches(handle, item) || HasWindow(item.Pid) || automatic?.Ready() == false) return false;
            if (item.PreviousWindow != 0 && GetWindowThreadProcessId(item.PreviousWindow, out var owner) != 0 &&
                owner == item.Pid)
            {
                // A close handler may prompt, veto or save asynchronously. Never escalate.
                return automatic?.Cancelled != true && !IsWindowVisible(item.PreviousWindow) && PostMessageW(item.PreviousWindow, 0x10, 0, 0)
                    && WaitForSingleObject(handle, 2000) == 0;
            }

            // Never escalate a missing tray window or an application that is still running.
            if (automatic != null && (item.IsRoot || item.PreviousWindow != 0 || automatic.Event.RootRunning)) return false;
            var target = OpenProcess(Query | Synchronize | Terminate, false, item.Pid);
            if (target == 0) return false;
            try
            {
                return Matches(target, item) && !HasWindow(item.Pid) &&
                    automatic?.Ready() != false && TerminateProcess(target, 1)
                    && WaitForSingleObject(target, 2000) == 0;
            }
            finally { CloseHandle(target); }
        }
        finally { CloseHandle(handle); }
    }

    private static bool Matches(nint handle, LeftoverProcess item)
    {
        if (WaitForSingleObject(handle, 0) != 258 ||
            !GetProcessTimes(handle, out var time, out _, out _, out _) ||
            Identity(item.Pid, DateTime.FromFileTimeUtc(time).Ticks) != Identity(item.Pid, item.StartUtcTicks) ||
            !IsProcessCritical(handle, out var critical) || critical) return false;
        var path = ReadImagePath(handle);
        return path != null &&
            (item.ImagePath == null || StringComparer.Ordinal.Equals(path, item.ImagePath)) &&
            StringComparer.OrdinalIgnoreCase.Equals(Path.GetFileNameWithoutExtension(path), item.Name);
    }

    private static bool HasWindow(int pid) => !EnumWindows((window, _) =>
    {
        GetWindowThreadProcessId(window, out var owner);
        return owner != pid || !IsWindowVisible(window);
    }, 0);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Entry
    {
        public uint Size, Usage;
        public int Pid;
        public nuint Heap;
        public uint Module, Threads;
        public int Parent, Priority;
        public uint Flags;
        private ImageName _name;

        // PROCESSENTRY32W stores 260 UTF-16 code units inline. Decode only new identities.
        [System.Runtime.CompilerServices.InlineArray(260)]
        private struct ImageName { private ushort _first; }

        public string ImageStem()
        {
            ReadOnlySpan<ushort> units = _name;
            var text = MemoryMarshal.Cast<ushort, char>(units);
            int end = text.IndexOf('\0');
            return Path.GetFileNameWithoutExtension(end < 0 ? text : text[..end]).ToString();
        }
    }

    // Only used to retire completed sessions. No process names or memory totals needed.
    private static bool HasLiveMember(HashSet<ProcessId> members)
    {
        foreach (var id in members)
        {
            var handle = OpenProcess(Query, false, id.Pid);
            if (handle == 0) continue;
            try
            {
                if (GetProcessTimes(handle, out var created, out var exit, out _, out _) &&
                    exit == 0 && Identity(id.Pid, DateTime.FromFileTimeUtc(created).Ticks) == id)
                    return true;
            }
            finally { CloseHandle(handle); }
        }
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Io { public ulong Reads, Writes, Other, ReadBytes, WriteBytes, OtherBytes; }

    [DllImport("kernel32", SetLastError = true)] private static extern nint CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32", SetLastError = true)] private static extern bool Process32FirstW(nint snapshot, ref Entry entry);
    [DllImport("kernel32", SetLastError = true)] private static extern bool Process32NextW(nint snapshot, ref Entry entry);
    [DllImport("kernel32")] private static extern bool GetProcessIoCounters(nint process, out Io io);
    [DllImport("kernel32")] private static extern bool IsProcessCritical(nint process, out bool critical);
    [DllImport("kernel32")] private static extern bool ProcessIdToSessionId(uint pid, out uint session);
    [DllImport("kernel32")] private static extern uint WaitForSingleObject(nint handle, uint timeout);
    [DllImport("kernel32")] private static extern bool TerminateProcess(nint process, uint code);
    [DllImport("user32")] private static extern bool PostMessageW(nint window, uint message, nint w, nint l);
}
