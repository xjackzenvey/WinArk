using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace WinArk;

// Explorer still owns the buttons. Move the real window with the glass so
// hit testing and accessibility follow it. An invisible appbar reserves only
// the extra space needed above the normal taskbar for maximized windows.
internal sealed class DockPlacement : IDisposable
{
    private const uint New = 0, Remove = 1, Query = 2, Set = 3, GetState = 4;
    private const uint Bottom = 3, AutoHide = 1, NoActivate = 0x10, NoZOrder = 4, NoSendChanging = 0x400;
    private readonly Dictionary<nint, Placement> _screens = [];
    private readonly DispatcherTimer _watch = new();
    private long _settleUntil;
    private bool _updating;

    public DockPlacement()
    {
        _watch.Tick += (_, _) =>
        {
            if (_updating) return;
            _updating = true;
            try
            {
                foreach (var placement in _screens.Values)
                {
                    if (placement.CommitPending()) _settleUntil = Environment.TickCount64 + 160;
                    placement.Align();
                }
                Schedule();
            }
            finally { _updating = false; }
        };
    }

    private void Schedule()
    {
        if (_screens.Count == 0) { _watch.Stop(); return; }
        bool settling = _settleUntil > Environment.TickCount64 || _screens.Values.Any(p => p.Pending);
        var interval = TimeSpan.FromMilliseconds(settling ? 16 : 200);
        if (_watch.Interval != interval) _watch.Interval = interval;
        _watch.Start();
    }

    public string? Apply(uint shell, DockOptions options)
    {
        if (_updating) return null;
        _updating = true;
        try
        {
            AppBar state = new() { Size = Marshal.SizeOf<AppBar>() };
            if ((SHAppBarMessage(GetState, ref state) & AutoHide) != 0)
            {
                Dispose();
                return "系统任务栏正在自动隐藏，暂不调整 Dock 的高度和间距。";
            }

            HashSet<nint> found = [];
            bool ok = true;
            foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            {
                nint tray = 0;
                while ((tray = FindWindowExW(0, tray, cls, null)) != 0)
                {
                    GetWindowThreadProcessId(tray, out uint pid);
                    if (pid != shell || !GetWindowRect(tray, out var bounds)) continue;
                    var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                    if (!GetMonitorInfoW(MonitorFromWindow(tray, 2), ref info)) continue;
                    uint dpi = GetDpiForWindow(tray);
                    if (dpi == 0) continue;
                    found.Add(tray);
                    if (_screens.TryGetValue(tray, out var existing) &&
                        (!existing.Screen.Equals(info.Bounds) || existing.Dpi != dpi || existing.Process != shell))
                    {
                        existing.Dispose();
                        _screens.Remove(tray);
                        continue;
                    }
                    if (!_screens.ContainsKey(tray))
                    {
                        if (Math.Abs(bounds.Bottom - info.Bounds.Bottom) > 2 || bounds.Height > bounds.Width)
                        {
                            ok = false;
                            continue;
                        }
                        _screens.Add(tray, new Placement(tray, pid, bounds, info.Bounds, dpi));
                    }
                    ok &= _screens[tray].Update(options);
                }
            }
            foreach (var key in _screens.Keys.Except(found).ToArray())
            {
                _screens[key].Dispose();
                _screens.Remove(key);
            }
            Schedule();
            if (_screens.Values.Any(p => p.ReservationFailed))
                return "无法为 Dock 预留桌面空间，最大化窗口可能与 Dock 重叠。";
            return ok && _screens.Count > 0 ? null : "无法完整调整 Dock 位置，请检查任务栏是否停靠在屏幕底部。";
        }
        finally { _updating = false; }
    }

    public void Dispose()
    {
        _watch.Stop();
        foreach (var placement in _screens.Values) placement.Dispose();
        _screens.Clear();
    }

    private sealed class Placement(nint tray, uint process, Rect original, Rect screen, uint dpi)
    {
        public Rect Screen { get; } = screen;
        public uint Dpi { get; } = dpi;
        public uint Process { get; } = process;
        public bool ReservationFailed { get; private set; }
        private Rect _target;
        private int _reserved;
        private int _requested;
        private long _commitAfter;
        public bool Pending => _commitAfter != 0;
        private AppBar _bar;
        private int Pixels(int value) => (int)Math.Round(value * Dpi / 96d);

        public bool Update(DockOptions options)
        {
            int height = Pixels(options.Height);
            int gap = Pixels(options.Gap);
            // Don't shrink the input surface below its normal height.
            int outer = Math.Max(original.Height, height);
            int y = Screen.Bottom - gap - (height + outer) / 2;
            _target = new Rect { Left = original.Left, Right = original.Right, Top = y, Bottom = y + outer };
            int extra = Math.Max(0, height + gap + Pixels(5) - original.Height);
            // ABM_SETPOS makes Explorer re-dock and reflows all maximized
            // windows. Move the taskbar on every input, coalesce only that
            // desktop reflow until the user pauses.
            if (_requested != extra || (!Pending && _reserved != extra))
            {
                _requested = extra;
                _commitAfter = _reserved == extra ? 0 : Environment.TickCount64 + 160;
                if (!Pending) ReservationFailed = false;
            }
            return Align();
        }

        public bool CommitPending()
        {
            if (!Pending || Environment.TickCount64 < _commitAfter) return false;
            _commitAfter = 0;
            if (!Live()) return false;
            ReservationFailed = !Reserve(_requested);
            if (ReservationFailed) Release();
            return true;
        }

        private bool Reserve(int extra)
        {
            if (extra == 0) { Release(); return true; }
            if (_bar.Window == 0)
            {
                // WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, WS_POPUP. Never shown.
                var handle = CreateWindowExW(0x08000080, "Static", "WinArk Dock margin", 0x80000000,
                    original.Left, original.Top - extra, original.Width, extra, 0, 0, 0, 0);
                if (handle == 0) return false;
                _bar = new AppBar { Size = Marshal.SizeOf<AppBar>(), Window = handle, Edge = Bottom, Callback = 0x8131 };
                if (SHAppBarMessage(New, ref _bar) == 0)
                {
                    DestroyWindow(handle);
                    _bar = default;
                    return false;
                }
            }
            _bar.Area = Screen;
            _bar.Area.Top = Screen.Bottom - extra;
            if (SHAppBarMessage(Query, ref _bar) == 0) return false;
            _bar.Area.Top = _bar.Area.Bottom - extra;
            if (SHAppBarMessage(Set, ref _bar) == 0) return false;
            _reserved = extra;
            var r = _bar.Area;
            return SetWindowPos(_bar.Window, 0, r.Left, r.Top, r.Width, r.Height, NoActivate | NoZOrder);
        }

        private bool Live()
        {
            GetWindowThreadProcessId(tray, out uint pid);
            return pid == Process && GetDpiForWindow(tray) == Dpi;
        }

        // Explorer can re-dock itself after an appbar notification.
        public bool Align()
        {
            if (!Live() || !GetWindowRect(tray, out var current)) return false;
            if (current.Equals(_target)) return true;
            if (current.Left != original.Left || current.Right != original.Right ||
                current.Top >= Screen.Bottom - 2 || current.Bottom < Screen.Bottom - Pixels(60)) return false;
            return Move(_target);
        }

        private bool Move(Rect r) => SetWindowPos(tray, 0, r.Left, r.Top, r.Width, r.Height,
            NoActivate | NoZOrder | NoSendChanging);

        private void Release()
        {
            if (_bar.Window == 0) return;
            SHAppBarMessage(Remove, ref _bar);
            DestroyWindow(_bar.Window);
            _bar = default;
            _reserved = 0;
        }

        public void Dispose()
        {
            Release();
            if (Live() && GetWindowRect(tray, out var current) && current.Equals(_target))
                Move(original);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct AppBar { public int Size; public nint Window; public uint Callback, Edge; public Rect Area; public nint Param; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Bounds, Work; public uint Flags; }

    [DllImport("shell32")] private static extern nuint SHAppBarMessage(uint message, ref AppBar bar);
    [DllImport("user32")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32")] private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("user32")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindWindowExW(nint parent, nint after, string name, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CreateWindowExW(uint ex, string name, string title, uint style, int x, int y, int width, int height,
        nint parent, nint menu, nint instance, nint data);
    [DllImport("user32")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
