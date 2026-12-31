using Microsoft.Win32;
using System.IO;
using System.Windows.Interop;

namespace WinArk.TaskbarCheck;

internal static partial class Program
{
    // Test the actual UI and registry operations in a volatile, non-startup key.
    // The user's real logon registration is never written by this check.
    private static async Task CheckStartup(MainWindow first, string file)
    {
        static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
            Console.WriteLine("PASS " + message);
        }
        first.Close();
        var keyPath = $@"Software\WinArk-StartupCheck-{Guid.NewGuid():N}";
        var exe = Path.Combine(AppContext.BaseDirectory, "WinArk.exe");
        var registration = new StartupRegistration(keyPath, exe);
        MainWindow? window = null;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(keyPath, true, RegistryOptions.Volatile);
            key.SetValue("Unrelated", "untouched");
            window = new MainWindow(file, registration) { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
            window.Show();
            await Task.Delay(180);
            window.Navigation.Navigate(typeof(SettingsPage));
            await Task.Delay(160);
            var page = Find<SettingsPage>(window) ?? throw new Exception("Settings page missing.");
            Check(page.StartupSwitch.IsChecked == false && key.GetValue("WinArk") == null, "No implicit registration");
            page.StartupSwitch.IsChecked = true;
            Check((string?)key.GetValue("WinArk") == $"\"{exe}\" --startup" && registration.Enabled,
                "Startup switch registers quoted executable and background argument");
            Check(!window.Settings.CloseToTray, "Close-to-tray is independent");
            window.Close();

            var settings = new UserSettings(file);
            Check(settings.TrySaveTaskbar(new(TaskbarStyle.Dock, 42), new(50, 19, 16)) &&
                settings.TrySaveLauncher(settings.Launcher with { Enabled = true, Transparency = 57 }), "Saved preferences");
            window = new MainWindow(file, registration);
            int visibleCount = 0;
            window.IsVisibleChanged += (_, _) => { if (window.IsVisible) visibleCount++; };
            window.StartInTray();
            for (int i = 0; i < 100 && !window.Taskbar.Status.StartsWith("已应用"); ++i)
                await Task.Delay(50);
            await window.Launcher.Index.Ready;
            var hwnd = new WindowInteropHelper(window).Handle;
            Check(hwnd != 0 && !IsWindowVisible(hwnd) && !window.IsLoaded && visibleCount == 0 &&
                window.TrayIcon?.Visible == true, "No visible window or page load at login, tray icon ready");
            Check(window.Taskbar.Status.StartsWith("已应用") && window.Settings.Taskbar == new TaskbarOptions(TaskbarStyle.Dock, 42),
                "Taskbar applied before opening any page");
            Check(window.Launcher.Registered && window.Launcher.Transparency == 57 && window.Launcher.Index.Catalog.StartCount > 0,
                "Hotkey, glass and application index ready while hidden");
            window.TrayIcon!.ContextMenuStrip!.Items[0].PerformClick();
            await Task.Delay(220);
            Check(window.IsVisible && !window.TrayIcon.Visible && window.Launcher.Registered &&
                Find<TaskbarPage>(window) != null, "Tray restores the same window and services");
            window.Navigation.Navigate(typeof(SettingsPage));
            await Task.Delay(180);
            var again = Find<SettingsPage>(window) ?? throw new Exception("Settings page missing after tray restore.");
            Check(again.StartupSwitch.IsChecked == true && again.CloseToTraySwitch.IsChecked == false,
                "Both switches restored independently");
            again.StartupSwitch.IsChecked = false;
            Check(key.GetValue("WinArk") == null && (string?)key.GetValue("Unrelated") == "untouched",
                "Disabling removes only the WinArk value");
            window.Close();
            Check(window.IsExiting && !window.Launcher.Registered, "Normal close still exits");

            window = new MainWindow(file, registration);
            window.StartInTray();
            await Task.Delay(250);
            window.TrayIcon!.ContextMenuStrip!.Items[2].PerformClick();
            Check(window.IsExiting && window.TrayIcon == null && !window.Launcher.Registered,
                "Direct tray exit cleans up before the first Show");
        }
        finally
        {
            if (window != null && !window.IsExiting) { window.IsExiting = true; window.Close(); }
            Registry.CurrentUser.DeleteSubKey(keyPath, false);
        }
    }
}
