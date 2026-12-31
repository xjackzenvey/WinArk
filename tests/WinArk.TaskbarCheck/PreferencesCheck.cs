using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WinArk.TaskbarCheck;

internal static partial class Program
{
    // Restart the real UI with an isolated file. Loading settings alone would
    // miss a regression where the controls or the native appearance stay stale.
    static async Task CheckPreferences(MainWindow first, string file)
    {
        MainWindow window = first;
        IEnumerable<FrameworkElement> Controls() => Find<TaskbarPage>(window)!.Surface.Children.Cast<FrameworkElement>();
        Slider Slider(string name) => Controls().OfType<Slider>().Single(s => s.Name == name);
        Border Card(TaskbarStyle style) => Controls().OfType<Border>().Single(c => c.Name == $"Mode{style}");
        void Select(TaskbarStyle style) => Card(style).RaiseEvent(
            new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        void VerifySaved(TaskbarStyle style, int level, DockOptions dock)
        {
            var saved = new UserSettings(file);
            if (saved.Taskbar != new TaskbarOptions(style, level) || saved.Dock != dock || saved.Launcher.Transparency != 58)
                throw new Exception($"Wrong persisted settings: {saved.Taskbar}, {saved.Dock}, {saved.Launcher.Transparency}");
        }

        async Task Restart(TaskbarStyle style, int level, DockOptions dock)
        {
            window.Close();
            if (!window.IsExiting)
            {
                if (window.IsVisible || window.TrayIcon?.Visible != true) throw new Exception("Expected tray mode.");
                window.TrayIcon.ContextMenuStrip!.Items[2].PerformClick();
            }
            VerifySaved(style, level, dock);
            window = new MainWindow(file) { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
            window.Show();
            await Task.Delay(250);
            var status = Controls().OfType<TextBlock>().Single(c => c.Name == "TaskbarStatus");
            string expected = style == TaskbarStyle.Default ? "正在使用系统默认" : "已应用";
            for (int i = 0; i < 60 && !status.Text.StartsWith(expected); i++) await Task.Delay(50);
            if (!status.Text.StartsWith(expected) || Card(style).BorderThickness.Left != 2 ||
                Slider("Transparency").Value != level || Slider("DockHeight").Value != dock.Height ||
                Slider("DockRadius").Value != dock.Radius || Slider("DockGap").Value != dock.Gap)
                throw new Exception($"Startup did not restore {style} {level}%: {status.Text}");
            Console.WriteLine($"PASS restart: {style} {level}%, {dock}");
        }

        try
        {
            var dock = new DockOptions(46, 16, 8);
            VerifySaved(TaskbarStyle.Default, 65, dock);
            if (!window.Settings.CloseToTray || Card(TaskbarStyle.Default).BorderThickness.Left != 2)
                throw new Exception("Legacy settings did not migrate.");
            Select(TaskbarStyle.Dock);
            Slider("DockGap").Value = 15;
            dock = dock with { Gap = 15 };
            Slider("Transparency").Value = 40;
            // Close before the debounce interval expires, then exit via tray.
            await Restart(TaskbarStyle.Dock, 40, dock);
            if (!window.Settings.TrySave(false)) throw new Exception("Cannot disable tray.");
            Select(TaskbarStyle.Acrylic);
            for (int i = 41; i <= 86; i++) Slider("Transparency").Value = i;
            await Task.Delay(450);
            VerifySaved(TaskbarStyle.Acrylic, 86, dock);
            if (!window.Settings.TrySaveLauncher(window.Settings.Launcher)) throw new Exception("Launcher save failed.");
            await Restart(TaskbarStyle.Acrylic, 86, dock);
            Select(TaskbarStyle.Clear);
            await Restart(TaskbarStyle.Clear, 86, dock);
            Select(TaskbarStyle.Default);
            await Restart(TaskbarStyle.Default, 86, dock);
            Select(TaskbarStyle.Acrylic);
            Slider("Transparency").Value = 0;
            await Restart(TaskbarStyle.Acrylic, 0, dock);
            Select(TaskbarStyle.Dock);
            Slider("Transparency").Value = 100;
            await Restart(TaskbarStyle.Dock, 100, dock);
        }
        finally
        {
            if (!window.IsExiting) { window.IsExiting = true; window.Close(); }
        }
    }
}
