using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Controls;

namespace WinArk;

public partial class SettingsPage : UserControl
{
    private bool _syncing;
    private Window? _owner;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            _owner = Host;
            _owner.Activated += RefreshStartup;
            RefreshStartup(this, EventArgs.Empty);
            CloseToTraySwitch.IsChecked = Host.Settings.CloseToTray;
        };
        Unloaded += (_, _) =>
        {
            if (_owner != null) _owner.Activated -= RefreshStartup;
            _owner = null;
        };
    }

    private MainWindow Host => (MainWindow)Window.GetWindow(this);

    private void RefreshStartup(object? sender, EventArgs e) => SyncStartup(null);

    private void ChangeStartup(object sender, RoutedEventArgs e)
    {
        if (!_syncing && IsLoaded && !Host.IsSnapshot) SyncStartup(StartupSwitch.IsChecked == true);
    }

    private void SyncStartup(bool? requested)
    {
        _syncing = true;
        try
        {
            if (requested.HasValue) Host.Startup.SetEnabled(requested.Value);
            StartupSwitch.IsChecked = Host.Startup.Enabled;
            StartupSwitch.IsEnabled = true;
            StartupError.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
        {
            StartupSwitch.IsChecked = requested == false;
            StartupSwitch.IsEnabled = requested.HasValue;
            StartupError.Text = $"无法{(requested.HasValue ? "更改" : "读取")}开机自启动设置。{ex.Message}";
            StartupError.Visibility = Visibility.Visible;
        }
        finally { _syncing = false; }
    }

    private void ChangeCloseBehavior(object sender, RoutedEventArgs e)
    {
        bool enabled = CloseToTraySwitch.IsChecked == true;
        if (!IsLoaded || enabled == Host.Settings.CloseToTray) return;
        if (Host.Settings.TrySave(enabled))
            SaveError.Visibility = Visibility.Collapsed;
        else
        {
            CloseToTraySwitch.IsChecked = Host.Settings.CloseToTray;
            SaveError.Text = "未能保存设置，请检查设置文件夹的写入权限。";
            SaveError.Visibility = Visibility.Visible;
        }
    }
}
