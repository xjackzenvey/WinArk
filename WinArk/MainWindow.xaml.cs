using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Wpf.Ui.Controls;

namespace WinArk;

public partial class MainWindow : FluentWindow
{
    private readonly string[] _args = Environment.GetCommandLineArgs().Skip(1).ToArray();
    internal Forms.NotifyIcon? TrayIcon { get; private set; }
    private System.Drawing.Icon? _icon;
    internal bool IsExiting { get; set; }
    internal UserSettings Settings { get; }
    internal LauncherController Launcher { get; }
    internal Taskbar Taskbar { get; }
    internal StartupRegistration Startup { get; }
    internal bool IsSnapshot => _args is ["--snapshot" or "--snapshot-settings" or "--snapshot-launcher", _];
    internal TaskbarOptions InitialTaskbar => _args switch
    {
        ["--snapshot", _] => new(TaskbarStyle.Dock, 25),
        ["--dock", var level] when int.TryParse(level, out int value) => new(TaskbarStyle.Dock, Math.Clamp(value, 0, 100)),
        ["--acrylic", var level] when int.TryParse(level, out int value) => new(TaskbarStyle.Acrylic, Math.Clamp(value, 0, 100)),
        _ => Settings.Taskbar
    };

    public MainWindow() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinArk", "settings.json"))
    { }

    internal MainWindow(string settingsFile, StartupRegistration? startup = null)
    {
        Settings = new UserSettings(settingsFile);
        Startup = startup ?? new StartupRegistration();
        Launcher = new LauncherController(Settings);
        Taskbar = new Taskbar(this);
        InitializeComponent();
        if (IsSnapshot) { Opacity = 0; ShowInTaskbar = false; ShowActivated = false; }
        else SourceInitialized += (_, _) =>
        {
            // Both controllers need the HWND but neither needs a visible page.
            Launcher.Attach(this);
            var appearance = InitialTaskbar;
            Taskbar.Apply(appearance.Style, appearance.Transparency, Settings.Dock);
        };
        Loaded += WindowLoaded;
    }

    internal void StartInTray()
    {
        new WindowInteropHelper(this).EnsureHandle();
        EnsureTrayIcon();
        TrayIcon!.Visible = true;
    }

    private async void WindowLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= WindowLoaded;
        Navigation.Navigate(_args switch
        {
            ["--snapshot-settings", _] => typeof(SettingsPage),
            ["--snapshot-launcher", _] => typeof(LauncherPage),
            _ => typeof(TaskbarPage)
        });
        if (!IsSnapshot) return;
        await Dispatcher.InvokeAsync(() => Root.UpdateLayout(), DispatcherPriority.ApplicationIdle);
        if (_args[0] == "--snapshot-launcher") await Launcher.Index.Ready;
        await Task.Delay(400);
        var image = new RenderTargetBitmap((int)Root.ActualWidth, (int)Root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        image.Render(Root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(_args[1]);
        encoder.Save(file);
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || IsExiting || IsSnapshot || !Settings.CloseToTray) return;
        e.Cancel = true;
        EnsureTrayIcon();
        TrayIcon!.Visible = true;
        Hide();
    }

    private void EnsureTrayIcon()
    {
        if (TrayIcon != null) return;
        using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/WinArk;component/WinArk.ico")).Stream;
        _icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开 WinArk", null, (_, _) => RestoreWindow());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => { IsExiting = true; Close(); });
        TrayIcon = new Forms.NotifyIcon { Icon = _icon, Text = "WinArk", ContextMenuStrip = menu };
        TrayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) RestoreWindow();
        };
    }

    internal void RestoreWindow()
    {
        if (IsExiting) return;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (TrayIcon != null) TrayIcon.Visible = false;
    }

    protected override void OnClosed(EventArgs e)
    {
        IsExiting = true;
        Taskbar.Dispose();
        Launcher.Dispose();
        if (TrayIcon != null)
        {
            TrayIcon.Visible = false;
            TrayIcon.ContextMenuStrip?.Dispose();
            TrayIcon.Dispose();
            TrayIcon = null;
        }
        _icon?.Dispose();
        base.OnClosed(e);
    }
}
