using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace WinArk;

internal enum TaskbarStyle { Default, Clear, Acrylic, Dock }

/// <summary>Controls only the XAML frames hosted by the Windows shell.</summary>
internal sealed class Taskbar : IDisposable
{
    // Keep in sync with Native/TaskbarVisual.cpp. Only small style codes are
    // exchanged. No pointers or arbitrary XAML are passed between processes.
    private const string Channel = "WinArk.TaskbarFrame.6";
    private const string Setting = "WinArk.TaskbarStyle.6";
    private const uint Update = 0x8000 + 0x352;
    private static readonly Guid Extension = new("d0aecc4c-db1e-4588-992b-63ca6e898f13");
    private readonly Window _window;
    public string Status { get; private set; } = "";
    public bool ShowStatus { get; private set; }
    public event Action<string>? StatusChanged;
    private readonly DispatcherTimer _monitor = new() { Interval = TimeSpan.FromSeconds(2) };
    private nint _owner;
    private uint _attemptedShell;
    private long _retryAfter;
    private bool _active;
    private bool _connecting;
    private bool _disposed;
    private string? _failure;
    internal event Action<bool>? DockWeatherChanged;
    public bool HasWeather { get; private set; }
    private DockOptions? _dock;
    private readonly DockPlacement _placement = new();

    public Taskbar(Window window)
    {
        _window = window;
        _monitor.Tick += (_, _) => Refresh();
    }

    private void Report(string status, bool show = true)
    {
        Status = status;
        ShowStatus = show;
        StatusChanged?.Invoke(status);
    }

    public void Apply(TaskbarStyle mode, int transparency, DockOptions? options = null)
    {
        if (_disposed) return;
        if (mode == TaskbarStyle.Default)
        {
            Restore();
            return;
        }
        _owner = new WindowInteropHelper(_window).Handle;
        _dock = mode == TaskbarStyle.Dock ? (options ?? new DockOptions()).Normalize() : null;
        if (_dock == null) _placement.Dispose();
        int code = mode switch
        {
            TaskbarStyle.Clear => 1,
            TaskbarStyle.Dock => 300 + Math.Clamp(transparency, 0, 100),
            _ => 100 + Math.Clamp(transparency, 0, 100)
        };
        // Atomic HWND property: bits 0..8 style, 9..15 height, 16..21 radius.
        if (_dock != null) code |= (_dock.Height << 9) | (_dock.Radius << 16);
        if (_owner == 0 || !SetPropW(_owner, Setting, code))
        {
            Report("无法写入任务栏设置。");
            return;
        }
        _active = true;
        _monitor.Start();
        Refresh();
    }

    private static uint ShellPid()
    {
        var tray = FindWindowExW(0, 0, "Shell_TrayWnd", null);
        if (tray == 0) return 0;
        GetWindowThreadProcessId(tray, out uint pid);
        return pid;
    }

    private static List<nint> Frames(uint pid)
    {
        List<nint> frames = [];
        nint handle = 0;
        // HWND_MESSAGE limits the search to message-only windows.
        while ((handle = FindWindowExW(-3, handle, Channel, null)) != 0)
        {
            GetWindowThreadProcessId(handle, out uint host);
            if (host == pid) frames.Add(handle);
        }
        return frames;
    }

    private string? Notify(List<nint> frames)
    {
        string? error = null;
        bool hasWeather = false;
        foreach (var frame in frames)
        {
            // Never hang the UI if the shell stops pumping messages.
            if (SendMessageTimeoutW(frame, Update, _owner, 0, 0x0002, 100, out var result) == 0)
                error = "资源管理器暂未响应，正在重试。";
            else if (result == 2)
                hasWeather = true;
            else if (result == -2)
                error = "另一个 WinArk 窗口正在控制任务栏。";
            else if (result != 1)
                error = $"无法更新任务栏背景（{result}），当前系统模板可能不兼容。";
        }
        if (hasWeather != HasWeather)
        {
            HasWeather = hasWeather;
            DockWeatherChanged?.Invoke(hasWeather);
        }
        return error;
    }

    // The slider always writes its latest value immediately, including while
    // the first connection is being established. Never queue stale values.
    private async void Refresh()
    {
        if (!_active || _connecting) return;
        var pid = ShellPid();
        if (pid == 0)
        {
            _attemptedShell = 0;
            _retryAfter = 0;
            Report("正在等待系统任务栏。");
            return;
        }
        var frames = Frames(pid);
        if (frames.Count == 0 && _attemptedShell != pid && Environment.TickCount64 >= _retryAfter)
        {
            _attemptedShell = pid;
            _connecting = true;
            _failure = null;
            Report("正在连接系统任务栏…");
            try
            {
                await Task.Run(() => Connect(pid));
                for (int i = 0; i < 60 && _active && Frames(pid).Count == 0; i++)
                    await Task.Delay(50);
            }
            catch (Exception ex)
            {
                // A newly started Explorer can publish Shell_TrayWnd before
                // the XAML diagnostics endpoint is ready.
                if (!_active) return;
                if (ex.HResult == unchecked((int)0x80070490))
                {
                    _attemptedShell = 0;
                    _retryAfter = Environment.TickCount64 + 3000;
                    _failure = "正在等待任务栏背景加载…";
                    Report(_failure);
                    return;
                }
                _failure = $"无法连接系统任务栏（0x{ex.HResult:X8}）。请选择初始模式后重试。";
                Trace.WriteLine(ex);
            }
            finally { _connecting = false; }
            if (!_active || pid != ShellPid()) return;
            frames = Frames(pid);
        }
        if (frames.Count == 0)
        {
            Report(_failure ?? "未找到任务栏的 XAML 背景。请选择初始模式后重试。");
            return;
        }
        _retryAfter = 0;
        var error = Notify(frames);
        if (_dock != null && error == null) error = _placement.Apply(pid, _dock);
        Report(error ?? "已应用到系统任务栏。", show: error != null);
    }

    private static void Connect(uint pid)
    {
        using var shell = Process.GetProcessById(checked((int)pid));
        using var current = Process.GetCurrentProcess();
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        if (!string.Equals(shell.MainModule?.FileName, explorer, StringComparison.OrdinalIgnoreCase)
            || shell.SessionId != current.SessionId || ShellPid() != pid)
            throw new InvalidOperationException("Only the current Explorer taskbar is supported.");

        const int notFound = unchecked((int)0x80070490);
        var tray = FindWindowExW(0, 0, "Shell_TrayWnd", null);
        if (tray == 0 || FindWindowExW(tray, 0, "Windows.UI.Composition.DesktopWindowContentBridge", null) == 0)
            throw new COMException("Waiting for the XAML island.", notFound);
        var module = VisualModule();
        for (int i = 1; i <= 1000; ++i)
        {
            int hr = InitializeXamlDiagnosticsEx($"VisualDiagConnection{i}", pid, "", module, Extension, null);
            if (hr == notFound) continue;
            Marshal.ThrowExceptionForHR(hr);
            return;
        }
        throw new COMException("XAML diagnostics unavailable.", notFound);
    }

    // Explorer can retain the extension for its lifetime. A per-build path
    // keeps rebuilds and application updates independent of that file lock.
    private static string VisualModule()
    {
        const string file = "WinArk.TaskbarVisual.dll";
        using var stream = typeof(Taskbar).Assembly.GetManifestResourceStream(file)
            ?? throw new FileNotFoundException(file);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        var version = Convert.ToHexString(SHA256.HashData(bytes));
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                "WinArk", "Native", version);
        Directory.CreateDirectory(path);
        var target = Path.Combine(path, file);
        if (!File.Exists(target))
        {
            using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
            output.Write(bytes);
        }
        if (!File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Native component differs from the embedded resource.");
        return target;
    }

    private void Restore()
    {
        _monitor.Stop();
        _dock = null;
        _placement.Dispose();
        string? error = null;
        if (_active)
        {
            _active = false;
            RemovePropW(_owner, Setting);
            error = Notify(Frames(ShellPid()));
            _retryAfter = 0;
            _attemptedShell = 0;
        }
        Report(error ?? "正在使用系统默认外观。", show: error != null);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Restore();
    }

    [DllImport("Windows.UI.Xaml.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int InitializeXamlDiagnosticsEx(string endpoint, uint pid, string diagnostics,
                                                         string module, Guid extension, string? data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindWindowExW(nint parent, nint after, string name, string? title);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool SetPropW(nint window, string property, nint value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint RemovePropW(nint window, string property);
    [DllImport("user32.dll")]
    private static extern nint SendMessageTimeoutW(nint window, uint message, nint w, nint l,
                                                   uint flags, uint timeout, out nint result);
}
