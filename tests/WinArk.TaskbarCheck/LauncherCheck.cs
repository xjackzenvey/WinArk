using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinArk.TaskbarCheck;

internal static partial class Program
{
    [DllImport("user32")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32")] static extern nint WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, nuint extra);

    // Opt-in live pointer check, using only this process's temporary WPF window.
    static async Task CheckGlassDrag(MainWindow win, string settings)
    {
        win.Navigation.Navigate(typeof(LauncherPage));
        win.Opacity = 1;
        win.Topmost = true;
        win.Activate();
        await Task.Delay(300);
        var page = Find<LauncherPage>(win) ?? throw new Exception("Launcher missing");
        await win.Launcher.Index.Ready;
        var slider = page.GlassSlider;
        var thumb = Find<System.Windows.Controls.Primitives.Thumb>(slider) ?? throw new Exception("Thumb missing");
        var handle = new WindowInteropHelper(win).Handle;
        var saved = System.Windows.Forms.Cursor.Position;
        win.Launcher.OpenSearch(slider);
        var popup = win.Launcher.Search!;
        popup.Query.Text = "power";
        await popup.Pending;
        await Task.Delay(300);
        if (!popup.IsActive || GetAsyncKeyState(1) < 0) throw new Exception("Cannot safely begin pointer test");
        var start = thumb.PointToScreen(new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2));
        var point = new System.Drawing.Point((int)start.X, (int)start.Y);
        if (WindowFromPoint(point) != handle) throw new Exception("Slider is obstructed");
        System.Windows.Forms.Cursor.Position = point;
        bool pressed = false;
        try
        {
            await Task.Delay(70);
            if (WindowFromPoint(point) != handle || System.Windows.Forms.Cursor.Position != point || !thumb.IsMouseOver)
                throw new Exception("Thumb is not under the cursor");
            mouse_event(2, 0, 0, 0, 0);
            pressed = true;
            await Task.Delay(100);
            if (!slider.IsMouseCaptureWithin || !popup.IsVisible) throw new Exception("Popup closed when grabbing slider");
            for (int value = 55; value >= 15; value -= 5)
            {
                if (System.Windows.Forms.Cursor.Position != point) throw new Exception("Pointer moved externally");
                double x = thumb.ActualWidth / 2 + (slider.ActualWidth - thumb.ActualWidth) * value / 100d;
                var next = slider.PointToScreen(new Point(x, slider.ActualHeight / 2));
                point = new((int)Math.Round(next.X), (int)Math.Round(next.Y));
                if (WindowFromPoint(point) != handle) throw new Exception("Slider obstructed while dragging");
                System.Windows.Forms.Cursor.Position = point;
                await Task.Delay(55);
                if (!popup.IsVisible || popup.Query.Text != "power" || popup.Results.Items.Count == 0 ||
                    Math.Abs(slider.Value - value) > 1 || win.Launcher.Transparency != slider.Value ||
                    popup.Panel.Background is not LinearGradientBrush tint ||
                    tint.GradientStops[0].Color.A != ((LinearGradientBrush)page.GlassPreview.Background).GradientStops[0].Color.A)
                    throw new Exception($"Drag failed at {value}%, value {slider.Value}, popup visible {popup.IsVisible}");
            }
        }
        finally
        {
            if (pressed) mouse_event(4, 0, 0, 0, 0);
            if (System.Windows.Forms.Cursor.Position == point) System.Windows.Forms.Cursor.Position = saved;
        }
        await Task.Delay(450);
        if (!popup.IsVisible || new UserSettings(settings).Launcher.Transparency != (int)slider.Value)
            throw new Exception("Popup did not persist or the setting was not saved");
        Console.WriteLine($"PASS 9 pointer moves, live input and results, slider at {slider.Value}%, setting saved.");
    }

    static async Task CheckGlass(MainWindow win, Window backdrop, string settings, string? output)
    {
        win.Navigation.Navigate(typeof(LauncherPage));
        await Task.Delay(280);
        var page = Find<LauncherPage>(win) ?? throw new Exception("Launcher not loaded.");
        await win.Launcher.Index.Ready;
        if (page.GlassSlider.Value != 60) throw new Exception("Incorrect default transparency.");
        var area = SystemParameters.WorkArea;
        backdrop.Width = 790;
        backdrop.Height = 595;
        backdrop.Top = area.Top + Math.Min(area.Height * .25, Math.Max(0, area.Height - 560)) - 24;
        backdrop.Left = area.Left + (area.Width - backdrop.Width) / 2;
        backdrop.Topmost = true;
        var test = new Border();
        backdrop.Content = test;
        var stripes = new DrawingGroup();
        using (var dc = stripes.Open())
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 22, 22));
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 11, 22));
        }
        test.Background = new DrawingBrush(stripes)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 22, 22)
        };
        backdrop.Show();
        await Task.Delay(120);
        win.Launcher.OpenSearch();
        var search = win.Launcher.Search!;
        var glass = FindWindow("Static", "WinArk Launcher Glass");
        if (glass == 0 || !IsWindowVisible(glass)) throw new Exception("Compositor backing window missing.");
        double dpi = VisualTreeHelper.GetDpi(search).DpiScaleX;
        int Px(double x) => (int)Math.Round(dpi * x);
        BitmapSource Read()
        {
            if (!GetWindowRect(new WindowInteropHelper(search).Handle, out var r) ||
                !GetWindowRect(glass, out var g) || !search.IsVisible || !IsWindowVisible(glass) ||
                Math.Abs(g.Top - r.Top - Px(24)) > 1 || Math.Abs(r.Bottom - g.Bottom - Px(40)) > 1 ||
                Math.Abs(g.Left - r.Left - Px(32)) > 1 || Math.Abs(r.Right - g.Right - Px(32)) > 1)
                throw new Exception("The backing layer did not follow the real popup.");
            return Capture(r, r.Left, r.Right - r.Left);
        }
        (double Average, int Range) Sample(BitmapSource image, double y)
        {
            int w = Px(88);
            var pixels = new byte[w * 4];
            image.CopyPixels(new Int32Rect(Px(440), Px(y), w, 1), pixels, 4 * w, 0);
            int[] values = Enumerable.Range(0, w).Select(i => (int)pixels[i * 4 + 1]).ToArray();
            return (values.Average(), values.Max() - values.Min());
        }
        await Task.Delay(250);
        Read();
        search.Query.Text = "power";
        await search.Pending;
        if (search.Results.Items.Count < 2) throw new Exception("Need two matches for material test.");
        await Task.Delay(300);
        double lastTop = 300, lastList = 300;
        foreach (int value in new[] { 0, 60, 100 })
        {
            page.GlassSlider.Value = value;
            await Task.Delay(190);
            var shot = Read();
            var top = Sample(shot, 55);
            var list = Sample(shot, 180);
            Console.WriteLine($"Glass {value}%: input={top.Average:F1}, list={list.Average:F1}, stripe contrast {top.Range}/{list.Range}");
            if (output != null)
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(shot));
                using var file = File.Create($"{output}-{value}.png");
                png.Save(file);
            }
            if (lastTop - top.Average < 15 || lastList - list.Average < 15 || list.Range > 24 || top.Range > 24)
                throw new Exception("Blur or live transparency failed.");
            lastTop = top.Average;
            lastList = list.Average;
        }
        test.Background = new SolidColorBrush(Color.FromRgb(18, 33, 86));
        // The backdrop and the glass are composed asynchronously by DWM.
        // Wait for both panes to reflect the new background, not a single frame.
        var change = Stopwatch.StartNew();
        while (true)
        {
            await Task.Delay(50);
            var changed = Read();
            double inputDelta = lastTop - Sample(changed, 55).Average;
            double listDelta = lastList - Sample(changed, 180).Average;
            if (inputDelta >= 25 && listDelta >= 25) break;
            if (change.ElapsedMilliseconds >= 1000)
                throw new Exception($"Glass did not reflect the backdrop change: input={inputDelta:F1}, list={listDelta:F1}");
        }
        Console.WriteLine($"Glass backdrop change observed after {change.ElapsedMilliseconds} ms");
        // The 300 ms settings debounce is independent of compositor timing.
        var save = Stopwatch.StartNew();
        while (save.ElapsedMilliseconds < 500 && new UserSettings(settings).Launcher.Transparency != 100)
            await Task.Delay(25);
        if (new UserSettings(settings).Launcher.Transparency != 100) throw new Exception("Transparency was not saved.");
        search.Query.Clear();
        await Task.Delay(180);
        Read();
        search.Hide();
        if (IsWindowVisible(glass)) throw new Exception("Orphan glass after hiding search.");
        win.Launcher.OpenSearch(page.GlassSlider);
        await Task.Delay(160);
        Read();
        if (search.PointToScreen(new Point(32, 24)).Y < page.GlassSlider.PointToScreen(new Point(0, page.GlassSlider.ActualHeight)).Y)
            throw new Exception("Preview overlaps transparency slider.");
        for (int value = 5; value <= 80; value += 5) page.GlassSlider.Value = value;
        win.Close();
        if (IsWindowVisible(glass) || new UserSettings(settings).Launcher.Transparency != 80)
            throw new Exception("Exit did not release the compositor or save the last value.");
        Console.WriteLine("PASS live glass, resizing, persistence, hide/show and exit.");
    }
    [DllImport("user32")] static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32")] static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32")] static extern bool PostMessageW(nint hwnd, uint message, nint wp, nint lp);

    [DllImport("user32")] static extern void keybd_event(byte key, byte scan, uint flags, nint extra);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);

    static async Task CheckLauncher(MainWindow win, string settings, string? output, bool live)
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception(name);
            Console.WriteLine("PASS " + name);
        }
        static async Task Until(Func<bool> ok, string name)
        {
            for (int i = 0; i < 180 && !ok(); ++i) await Task.Delay(50);
            Check(ok(), name);
        }
        static void SaveWindow(SearchWindow window, string file)
        {
            window.UpdateLayout();
            var image = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(window);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(file);
            png.Save(stream);
        }
        var folder = Directory.CreateTempSubdirectory("WinArk-launcher-");
        string child = Directory.CreateDirectory(System.IO.Path.Combine(folder.FullName, "WinArk 测试资料")).FullName;
        string data = System.IO.Path.Combine(child, "WinArk 一份文档.txt");
        string other = System.IO.Path.Combine(child, "WinArk 新增项.txt");
        string link = System.IO.Path.Combine(folder.FullName, "WinArk 启动测试.lnk");
        string id = Guid.NewGuid().ToString("N");
        using var launched = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\WinArk.LauncherCheck." + id);
        var launcher = win.Launcher;
        var index = launcher.Index;
        LauncherItem[] FindBy(string query) => index.Catalog.Search(query, CancellationToken.None);
        try
        {
            var many = Enumerable.Range(0, 100000).Select(i => new LauncherItem(
                $"report-{i:D6}.txt", $"C:\\demo\\{i}", ResultKind.File)).Append(
                    new LauncherItem("Report", "C:\\demo\\Report", ResultKind.Folder)).ToArray();
            var catalog = new LauncherCatalog(many, 0, [], false);
            var matches = catalog.Search("report", CancellationToken.None);
            Check(matches.Length == LauncherCatalog.Limit && matches[0].Name == "Report" &&
                matches[1].Name == "report-000000.txt", "Large catalog keeps exact matches and bounded results");

            File.WriteAllText(data, "TextNotInIndex123");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
            dynamic shortcut = shell.CreateShortcut(link);
            shortcut.TargetPath = Environment.ProcessPath!;
            shortcut.Arguments = "--launch-probe " + id;
            shortcut.Save();
            Marshal.ReleaseComObject(shortcut);
            Marshal.ReleaseComObject(shell);

            win.Navigation.Navigate(typeof(LauncherPage));
            await Task.Delay(250);
            var page = Find<LauncherPage>(win) ?? throw new Exception("Launcher navigation failed.");
            await index.Ready;
            Console.WriteLine($"Start menu: {index.Catalog.StartCount}, {index.Error}");
            Check(!page.Shortcut.IsChecked!.Value && !launcher.Registered, "Opt-in default");
            Check(index.Error == null && !index.Catalog.ShellUnavailable && index.Catalog.StartCount > 0, "Shell app enumeration");
            Check(index.Catalog.Items.Any(i => i.Target.StartsWith("shell:AppsFolder\\")), "Packaged apps included");
            Check(index.Catalog.Items.Any(i => i.Target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)), "Desktop shortcuts included");
            Check(FindBy("calc").Any(i => i.Target.Contains("WindowsCalculator", StringComparison.OrdinalIgnoreCase)), "Packaged application alias");
            page.AddSources([link, link, folder.FullName, child]);
            await index.Ready;
            var saved = new UserSettings(settings);
            Check(saved.Launcher.Applications.Length == 1 && saved.Launcher.Folders.Length == 2, "Sources persisted without duplicates");
            Check(FindBy("WINARK 文档").Count(i => i.Target == data) == 1 && FindBy("TextNotInIndex123").Length == 0,
                "Recursive file name search, no duplicated paths or content search");
            Check(FindBy("测试资料").Any(i => i.Target == child && i.Kind == ResultKind.Folder), "Nested folder is searchable");
            Check(FindBy("启动测试").Count(i => i.Target == link) == 1, "Explicit shortcut and folder deduplicated");
            File.WriteAllText(other, "test");
            await Until(() => FindBy("新增项").Any(i => i.Target == other), "New file picked up automatically");
            File.Delete(other);
            await Until(() => !FindBy("新增项").Any(i => i.Target == other), "Deleted file removed automatically");

            if (!RegisterHotKey(0, 987, 0x4001, 32)) throw new Exception("Alt+Space is busy. Close other launchers to run this integration test.");
            try
            {
                page.Shortcut.IsChecked = true;
                Check(!launcher.Registered && !new UserSettings(settings).Launcher.Enabled && !string.IsNullOrEmpty(launcher.Error),
                    "Hotkey conflict reported, not persisted as active");
            }
            finally { UnregisterHotKey(0, 987); }
            page.Shortcut.IsChecked = true;
            Check(launcher.Registered && new UserSettings(settings).Launcher.Enabled, "Registered Alt+Space");
            Check(win.Settings.TrySave(true) && win.Settings.TrySaveTaskbar(win.Settings.Taskbar, new(53, 19, 10)) &&
                new UserSettings(settings).Launcher.Folders.Length == 2, "Tray and Dock changes preserve sources");
            var handle = new WindowInteropHelper(win).Handle;
            win.Close();
            Check(!win.IsVisible && win.TrayIcon?.Visible == true, "Hidden to tray");
            void Toggle() => PostMessageW(handle, 0x0312, 0x5741, (32 << 16) | 1);
            Toggle();
            await Until(() => launcher.Search?.IsVisible == true, "Hotkey message opens popup from tray");
            var search = launcher.Search!;
            await Task.Delay(150);
            Check(search.Query.IsKeyboardFocused, "Query has keyboard focus");
            void KeyPress(Key key) => search.Query.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(search), Environment.TickCount, key)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            search.Query.Text = "power";
            await search.Pending;
            await Task.Delay(440);
            if (output != null) SaveWindow(search, output);
            Check(search.Results.Items.Count > 1, "Multiple matches");
            KeyPress(Key.Down);
            Check(search.Results.SelectedIndex == 1, "Arrow navigation");
            KeyPress(Key.Escape);
            Check(!search.IsVisible, "Escape dismisses search");
            Toggle();
            await Until(() => search.IsVisible, "Popup reusable");
            search.Query.Text = "启动测试";
            await search.Pending;
            Check((search.Results.SelectedItem as LauncherItem)?.Target == link, "Top match is selected");
            KeyPress(Key.Enter);
            await Until(() => launched.WaitOne(0), "Enter launches real test shortcut with its arguments");
            Check(!search.IsVisible, "Launched item closes popup");
            if (live)
            {
                if (Enumerable.Range(8, 248).Any(i => GetAsyncKeyState(i) < 0))
                    throw new Exception("Keyboard in use. Cannot run live check.");
                keybd_event(0x12, 0, 0, 0);
                keybd_event(0x20, 0, 0, 0);
                keybd_event(0x20, 0, 2, 0);
                keybd_event(0x12, 0, 2, 0);
                await Until(() => search.IsVisible && search.Query.IsKeyboardFocused, "System Alt+Space opens search from tray");
                if (Process.GetProcessesByName("CalculatorApp").Length == 0)
                {
                    search.Query.Text = "calc";
                    await search.Pending;
                    search.Results.SelectedItem = search.Results.Items.Cast<LauncherItem>()
                        .First(i => i.Target.Contains("WindowsCalculator", StringComparison.OrdinalIgnoreCase));
                    await Task.Delay(300);
                    KeyPress(Key.Enter);
                    await Until(() => Process.GetProcessesByName("CalculatorApp").Any(p => p.MainWindowHandle != 0),
                        "Store app started via search");
                    var calculator = Process.GetProcessesByName("CalculatorApp").Single();
                    calculator.CloseMainWindow();
                }
                else search.Hide();
            }
            win.RestoreWindow();
            page.Shortcut.IsChecked = false;
            Check(!launcher.Registered && !new UserSettings(settings).Launcher.Enabled, "Shortcut disabled");
            Check(RegisterHotKey(0, 987, 0x4001, 32), "Hotkey available after disabling");
            UnregisterHotKey(0, 987);
            launcher.UpdateSources([], []);
            await index.Ready;
            var reset = new UserSettings(settings);
            Check(reset.CloseToTray && reset.Dock == new DockOptions(53, 19, 10) && reset.Launcher.Folders.Length == 0,
                "Launcher updates preserve tray and Dock preferences");
            Check(FindBy("测试资料").Length == 0 && File.Exists(data), "Remove source without deleting files");
            win.Navigation.Navigate(typeof(TaskbarPage));
            await Task.Delay(200);
            Check(index.Catalog.Items.Length == 0, "Unused index released on navigation");
            launcher.SetEnabled(true);
            win.IsExiting = true;
            win.Close();
            var again = new MainWindow(settings) { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
            again.Show();
            try
            {
                await again.Launcher.Index.Ready;
                Check(again.Launcher.Registered && again.Launcher.Index.Catalog.StartCount > 0,
                    "Saved preference registers and indexes without visiting launcher page");
            }
            finally { again.IsExiting = true; again.Close(); }
            Check(RegisterHotKey(0, 987, 0x4001, 32), "Exiting releases global hotkey");
            UnregisterHotKey(0, 987);
        }
        finally
        {
            foreach (string path in new[] { other, data, link }) File.Delete(path);
            Directory.Delete(child);
            folder.Delete();
        }
    }
}
