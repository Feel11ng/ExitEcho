using System.Runtime.InteropServices;
using ExitEcho.App.Localization;

namespace ExitEcho.App;

// A hidden top-level window receives shell callbacks even after Explorer restarts.
// Use a standard Windows popup on demand, without constructing WinForms controls.
internal sealed class ShellTray : IDisposable
{
    private const uint Callback = 0x8001;
    private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private readonly TrayHost _app;
    private readonly Action _exit;
    private readonly SubclassProc _proc;
    private IconData _data;
    private bool _added;
    private bool _menuOpen, _localized;
    internal void Wake()
    {
        if (_data.Window != 0) PostMessage(_data.Window, 0, 0, 0);
    }
    private long _lastRelease = -10000, _doubleClick = -10000;

    public ShellTray(TrayHost app, Action exit)
    {
        _app = app;
        _exit = exit;
        _proc = Handle;
    }

    public bool Start()
    {
        if (_taskbarCreated == 0 || Environment.ProcessPath is not { } path) return false;
        _data.Size = (uint)Marshal.SizeOf<IconData>();
        _data.Window = CreateWindowEx(0x80, "STATIC", "ExitEcho.Tray", 0x80000000,
            0, 0, 0, 0, 0, 0, 0, 0);
        if (_data.Window == 0 || !SetWindowSubclass(_data.Window, _proc, 1, 0)) return false;
        _data.Id = 1;
        _data.Flags = 1 | 2 | 4; // callback, icon, tooltip
        _data.Message = Callback;
        _data.Tip = "ExitEcho";
        ExtractIconEx(path, 0, 0, out _data.Icon, 1);
        return _added = _data.Icon != 0 && Shell_NotifyIcon(0, ref _data);
    }

    private nint Handle(nint hwnd, uint message, nuint wp, nint lp, nuint id, nuint user)
    {
        if (message == _taskbarCreated)
        {
            if (_data.Icon != 0) _added = Shell_NotifyIcon(0, ref _data);
            return 0;
        }
        if (message != Callback || wp != _data.Id) return DefSubclassProc(hwnd, message, wp, lp);
        switch ((int)lp)
        {
            case 0x202: // WM_LBUTTONUP
                if (Environment.TickCount64 - _doubleClick >= GetDoubleClickTime())
                {
                    _lastRelease = Environment.TickCount64;
                    _app.Post(_app.OpenMain);
                }
                break;
            case 0x203: // WM_LBUTTONDBLCLK
                _doubleClick = Environment.TickCount64;
                if (_doubleClick - _lastRelease > GetDoubleClickTime()) _app.Post(_app.OpenMain);
                _lastRelease = -10000;
                break;
            case 0x205: // WM_RBUTTONUP
                if (!_menuOpen) _app.Post(ShowMenu);
                break;
        }
        return 0;
    }

    private void ShowMenu()
    {
        if (_menuOpen || _data.Window == 0 || !GetCursorPos(out var point)) return;
        var menu = CreatePopupMenu();
        if (menu == 0) return;
        _menuOpen = true;
        uint result;
        try
        {
            if (Loc.Language != _app.Settings.Language || !_localized)
            {
                Loc.LoadTrayLanguage(_app.Settings.Language);
                _localized = true;
            }
            AppendMenu(menu, 0, 1, Loc.Get("TrayOpen"));
            AppendMenu(menu, 0, 2, Loc.Get(_app.IsPaused ? "ResumeMonitoring" : "PauseMonitoring"));
            AppendMenu(menu, 0, 3, Loc.Get("TraySettings"));
            AppendMenu(menu, 0, 4, Loc.Get("TrayExit"));
            SetForegroundWindow(_data.Window);
            result = TrackPopupMenu(menu, 0x102, point.X, point.Y, 0, _data.Window, 0);
            PostMessage(_data.Window, 0, 0, 0);
        }
        finally { DestroyMenu(menu); _menuOpen = false; }
        switch (result)
        {
            case 1: _app.OpenMain(); break;
            case 2: _app.ToggleMonitoring(); break;
            case 3: _app.OpenSettings(); break;
            case 4: _exit(); break;
        }
    }

    public void Dispose()
    {
        if (_added) Shell_NotifyIcon(2, ref _data);
        if (_data.Window != 0)
        {
            RemoveWindowSubclass(_data.Window, _proc, 1);
            DestroyWindow(_data.Window);
        }
        if (_data.Icon != 0) DestroyIcon(_data.Icon);
        _data = default;
        _added = false;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Timeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    private delegate nint SubclassProc(nint hwnd, uint message, nuint wp, nint lp, nuint id, nuint user);
    [DllImport("comctl32")] private static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint data);
    [DllImport("comctl32")] private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc proc, nuint id);
    [DllImport("comctl32")] private static extern nint DefSubclassProc(nint hwnd, uint message, nuint wp, nint lp);
    [DllImport("shell32", CharSet=CharSet.Unicode)] private static extern bool Shell_NotifyIcon(uint action, ref IconData data);
    [DllImport("shell32", CharSet=CharSet.Unicode)] private static extern uint ExtractIconEx(string path, int index, nint large, out nint small, uint count);
    [DllImport("user32", CharSet=CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32", CharSet=CharSet.Unicode)] private static extern nint CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] private static extern uint GetDoubleClickTime();
    [DllImport("user32")] private static extern nint CreatePopupMenu();
    [DllImport("user32")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32", CharSet=CharSet.Unicode)] private static extern bool AppendMenu(nint menu, uint flags, nuint id, string text);
    [DllImport("user32")] private static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")] private static extern uint TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint hwnd, nint rect);
    [DllImport("user32")] private static extern bool PostMessage(nint hwnd, uint msg, nuint wp, nint lp);
}
