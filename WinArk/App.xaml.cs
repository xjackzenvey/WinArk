using System.Windows;

namespace WinArk;

public partial class App : Application
{
    private EventWaitHandle? _open;
    private RegisteredWaitHandle? _listener;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool snapshot = e.Args is ["--snapshot" or "--snapshot-settings" or "--snapshot-launcher", _];
        bool background = e.Args is [StartupRegistration.Argument];
        if (!snapshot)
        {
            _open = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WinArk.OpenWindow.v1", out bool first);
            if (!first)
            {
                // A delayed Windows logon launch should not bring an existing
                // instance to the foreground. A normal second launch should.
                if (!background) _open.Set();
                Shutdown();
                return;
            }
        }

        var window = new MainWindow();
        MainWindow = window;
        if (_open != null)
        {
            _listener = ThreadPool.RegisterWaitForSingleObject(_open, (_, _) =>
                Dispatcher.InvokeAsync(window.RestoreWindow), null, Timeout.Infinite, false);
        }
        SessionEnding += (_, _) => window.IsExiting = true;
        if (background) window.StartInTray();
        else window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _listener?.Unregister(null);
        _open?.Dispose();
        base.OnExit(e);
    }
}
