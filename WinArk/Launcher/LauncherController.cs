using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace WinArk;

internal sealed class LauncherController(UserSettings settings) : IDisposable
{
    private const int HotkeyId = 0x5741, WmHotkey = 0x0312;
    private const uint Alt = 0x0001, NoRepeat = 0x4000, Space = 0x20;
    private HwndSource? _source;
    internal SearchWindow? Search { get; private set; }
    public LauncherIndex Index { get; } = new(settings);
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(300) };
    public int Transparency { get; private set; } = settings.Launcher.Transparency;
    public LauncherOptions Options => settings.Launcher with { Transparency = Transparency };
    public event Action? SaveFailed;
    public bool Registered { get; private set; }
    public string? Error { get; private set; }

    public void Attach(Window window)
    {
        _source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
        _source.AddHook(HandleMessage);
        _save.Tick += (_, _) => FlushTransparency();
        if (Options.Enabled && Register()) Index.Start();
    }

    public void SetTransparency(int value)
    {
        value = Math.Clamp(value, 0, 100);
        if (Transparency == value) return;
        Transparency = value;
        Search?.SetTransparency(value);
        _save.Stop();
        _save.Start();
    }

    private void FlushTransparency()
    {
        _save.Stop();
        if (Transparency == settings.Launcher.Transparency || settings.TrySaveLauncher(Options)) return;
        Error = "已更新毛玻璃效果，但无法保存透明度。请检查设置文件夹的写入权限。";
        SaveFailed?.Invoke();
    }

    private bool Register()
    {
        if (Registered) return true;
        if (_source != null && RegisterHotKey(_source.Handle, HotkeyId, Alt | NoRepeat, Space))
        {
            Registered = true;
            return true;
        }
        int error = Marshal.GetLastWin32Error();
        Error = error == 1409 ? "Alt + 空格已被占用，请先在其他应用中释放快捷键，再重新开启。"
            : $"无法注册 Alt + 空格（{error}），请检查快捷键冲突。";
        return false;
    }

    private void Unregister()
    {
        if (Registered && _source is { IsDisposed: false }) UnregisterHotKey(_source.Handle, HotkeyId);
        Registered = false;
    }

    public void SetEnabled(bool enabled)
    {
        Error = null;
        if (enabled && !Register()) return;
        if (!settings.TrySaveLauncher(Options with { Enabled = enabled }))
        {
            if (enabled) Unregister();
            Error = "无法保存启动台设置，请检查设置文件夹的写入权限。";
            return;
        }
        if (enabled) Index.Start();
        else
        {
            Unregister();
            Search?.Hide();
        }
    }

    public void UpdateSources(string[] apps, string[] folders)
    {
        if (!settings.TrySaveLauncher(Options with { Applications = apps, Folders = folders }))
        {
            Error = "无法保存索引范围，请检查设置文件夹的写入权限。";
            return;
        }
        if (!Options.Enabled || Registered) Error = null;
        Index.Refresh();
    }

    private nint HandleMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == WmHotkey && wParam == HotkeyId && Registered)
        {
            handled = true;
            if (Search?.IsVisible == true) Search.Hide();
            else OpenSearch();
        }
        return 0;
    }

    public void OpenSearch(FrameworkElement? adjuster = null)
    {
        Index.Start();
        Search ??= new SearchWindow(Index, Transparency);
        Search.Present(adjuster);
    }

    // Only open a selected catalog item. Never interpret the query as a command line.
    internal static void Launch(LauncherItem item)
    {
        var info = new ProcessStartInfo(item.Target) { UseShellExecute = true };
        if (!item.Target.StartsWith("shell:AppsFolder\\", StringComparison.OrdinalIgnoreCase))
        {
            if (!File.Exists(item.Target) && !Directory.Exists(item.Target))
                throw new FileNotFoundException("此项目已移动或删除，请刷新索引。");
            if (item.Kind == ResultKind.Application) info.WorkingDirectory = Path.GetDirectoryName(item.Target);
        }
        Process.Start(info)?.Dispose();
    }

    public void Dispose()
    {
        FlushTransparency();
        Unregister();
        if (_source is { IsDisposed: false }) _source.RemoveHook(HandleMessage);
        _source = null;
        Search?.Shutdown();
        Index.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);
}
