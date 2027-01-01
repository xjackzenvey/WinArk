// Opt-in, interactive UI integration check. Requires the primary taskbar at
// the bottom of an unlocked desktop and an empty area at x=200..360.
// A thin patterned window goes *behind* the real taskbar for the duration.
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace WinArk.TaskbarCheck;

internal static partial class Program
{
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindow(string name, string? title);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, uint flags);
    [DllImport("user32")] static extern bool GetWindowRect(nint h, out Bounds rect);
    [DllImport("user32")] static extern uint GetDpiForWindow(nint h);
    [DllImport("user32")] static extern bool SystemParametersInfoW(uint action, uint param, out Bounds rect, uint flags);
    struct Bounds { public int Left, Top, Right, Bottom; }
    [DllImport("user32")] static extern nint GetDC(nint hwnd);
    [DllImport("user32")] static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32")] static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32")] static extern bool BitBlt(nint dc, int x, int y, int w, int h, nint src, int sx, int sy, uint op);
    [DllImport("gdi32")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);

    const int X = 200, Width = 690;
    static readonly List<(string Name, BitmapSource Image)> Samples = [];

    static BitmapSource Capture(Bounds r, int x = X, int width = Width)
    {
        int height = r.Bottom - r.Top;
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen);
        nint bitmap = CreateCompatibleBitmap(screen, width, height);
        nint previous = SelectObject(memory, bitmap);
        try
        {
            if (!BitBlt(memory, 0, 0, width, height, screen, x, r.Top, 0x00CC0020))
                throw new InvalidOperationException("Could not capture taskbar.");
            return Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        }
        finally
        {
            SelectObject(memory, previous);
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    static Window Backdrop()
    {
        var surface = new Canvas
        {
            Width = Width,
            Height = 140,
            Background = new LinearGradientBrush(
            Color.FromRgb(4, 147, 231), Color.FromRgb(118, 44, 203), 0)
        };
        string[] stripes = ["#000000", "#ffffff", "#000000", "#ffffff", "#0067da", "#ffac20", "#0037c0", "#ff7350"];
        for (int i = 0; i < stripes.Length; i++)
        {
            var bar = new Rectangle { Width = 40, Height = 140, Fill = (Brush)new BrushConverter().ConvertFromString(stripes[i])! };
            Canvas.SetLeft(bar, i * 40);
            surface.Children.Add(bar);
        }
        for (int i = 0; i < 10; i++)
        {
            var line = new Rectangle { Width = 8, Height = 200, Fill = Brushes.White, Opacity = .85, RenderTransform = new RotateTransform(25) };
            Canvas.SetLeft(line, 395 + 16 * i);
            surface.Children.Add(line);
        }
        return new Window
        {
            Title = "WinArk Taskbar Check",
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowActivated = false,
            Width = Width,
            Height = 140,
            Content = new Viewbox { Stretch = Stretch.Fill, Child = surface }
        };
    }

    static void Save(string path)
    {
        int row = Samples[0].Image.PixelHeight + 12;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(242, 246, 252)), null, new Rect(0, 0, Width + 180, row * Samples.Count + 12));
            int top = 12;
            foreach (var (name, img) in Samples)
            {
                var text = new FormattedText(name, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface("Microsoft YaHei UI"), 16, Brushes.MidnightBlue, 1);
                dc.DrawText(text, new Point(18, top + (img.PixelHeight - text.Height) / 2));
                dc.DrawImage(img, new Rect(164, top, Width, img.PixelHeight));
                top += row;
            }
        }
        var output = new RenderTargetBitmap(Width + 180, row * Samples.Count + 12, 96, 96, PixelFormats.Pbgra32);
        output.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(output));
        using var file = File.Create(path);
        png.Save(file);
    }

    static T? Find<T>(DependencyObject node) where T : DependencyObject
    {
        if (node is T control) return control;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); ++i)
            if (Find<T>(VisualTreeHelper.GetChild(node, i)) is T child) return child;
        return null;
    }

    static async Task CheckTray(MainWindow win, TaskbarPage original, string file)
    {
        static void Assert(bool ok, string check)
        {
            if (!ok) throw new Exception(check);
            Console.WriteLine("PASS " + check);
        }
        win.Navigation.Navigate(typeof(SettingsPage));
        await Task.Delay(150);
        var page = Find<SettingsPage>(win) ?? throw new Exception("Settings page missing");
        var toggle = page.CloseToTraySwitch;
        Assert(toggle.IsChecked == false, "Tray disabled by default");
        toggle.IsChecked = true;
        Assert(new UserSettings(file).CloseToTray, "Tray preference survives reloading");
        win.Navigation.Navigate(typeof(TaskbarPage));
        await Task.Delay(150);
        Assert(ReferenceEquals(original, Find<TaskbarPage>(win)), "Navigation preserves taskbar page");
        win.Close();
        await Task.Delay(200);
        Assert(!win.IsVisible && !win.IsExiting && win.TrayIcon?.Visible == true, "Close hides to tray");
        var menu = win.TrayIcon!.ContextMenuStrip!;
        menu.Items[0].PerformClick();
        await Task.Delay(100);
        Assert(win.IsVisible && win.TrayIcon.Visible, "Tray menu restores window without hiding the icon");
        win.Navigation.Navigate(typeof(SettingsPage));
        await Task.Delay(130);
        Assert(toggle.IsChecked == true, "Setting stays enabled after restore");
        win.Close();
        menu.Items[2].PerformClick();
        Assert(win.IsExiting && win.TrayIcon == null, "Exit closes and disposes tray icon");
        var again = new MainWindow(file) { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
        again.Show();
        await Task.Delay(150);
        again.Navigation.Navigate(typeof(SettingsPage));
        await Task.Delay(150);
        var reloaded = Find<SettingsPage>(again)!.CloseToTraySwitch;
        Assert(reloaded.IsChecked == true, "Restored switch on next launch");
        reloaded.IsChecked = false;
        again.Close();
        Assert(again.IsExiting && !new UserSettings(file).CloseToTray, "Turning off restores regular exit");
    }

    // Use the same pixels and the same underlying pattern in both states.
    // Ignore the Start button, clock, application icons and the taskbar edge.
    static async Task CheckFocus(nint tray, Bounds bounds, string? output)
    {
        var previous = GetForegroundWindow();
        if (previous == 0 || previous == tray)
            throw new InvalidOperationException("Focus a regular application before running this check.");
        byte[] Read(string title, nint expected)
        {
            if (GetForegroundWindow() != expected)
                throw new InvalidOperationException("Foreground window changed during measurement.");
            var image = Capture(bounds);
            Samples.Add((title, image));
            const int width = 312, height = 18;
            byte[] data = new byte[width * height * 4];
            image.CopyPixels(new Int32Rect(4, 8, width, height), data, width * 4, 0);
            return data;
        }
        try
        {
            await Task.Delay(700);
            var app = Read("前台应用聚焦", previous);
            if (!SetForegroundWindow(tray)) throw new InvalidOperationException("Cannot activate the taskbar.");
            await Task.Delay(800);
            var bar = Read("任务栏聚焦", tray);
            if (output != null) Save(output);
            var rgb = Enumerable.Range(0, app.Length).Where(i => i % 4 != 3).ToArray();
            double difference = rgb.Average(i => Math.Abs(app[i] - bar[i]));
            Console.WriteLine($"App mean={rgb.Average(i => app[i]):F2}, taskbar mean={rgb.Average(i => bar[i]):F2}, mean absolute RGB difference={difference:F2}");
            if (difference > 2) throw new InvalidOperationException("Taskbar material changed with focus.");
        }
        finally
        {
            if (GetForegroundWindow() == tray) SetForegroundWindow(previous);
        }
    }

    // This path checks the window manager and persisted settings without sampling the desktop.
    static async Task CheckPlacement(MainWindow win, TaskbarPage page, nint tray, Bounds original,
                                     Action<string> click, TextBlock status, string file)
    {
        Slider Control(string name) => page.Surface.Children.OfType<Slider>().Single(s => s.Name == name);
        var size = Control("DockHeight");
        var gap = Control("DockGap");
        var radius = Control("DockRadius");
        int Pixels(int value) => (int)Math.Round(value * GetDpiForWindow(tray) / 96d);
        if (!SystemParametersInfoW(0x30, 0, out var work, 0)) throw new Exception("Work area unavailable.");
        void VerifyPreview(DockOptions expected)
        {
            page.UpdateLayout();
            var panel = page.Surface.Children.OfType<Border>().Single(b => b.Name == "DockPreview");
            var scene = page.Surface.Children.OfType<Border>().Single(b => b.Name == "PreviewScene");
            if (!panel.IsVisible || panel.Height != expected.Height || panel.CornerRadius.TopLeft != expected.Radius ||
                Canvas.GetTop(scene) + scene.Height - Canvas.GetTop(panel) - panel.Height != expected.Gap)
                throw new Exception("Preview did not follow the Dock settings.");
            foreach (var input in new[] { size, gap, radius })
            {
                var point = input.TranslatePoint(new Point(input.ActualWidth / 2, input.ActualHeight / 2), page.Surface);
                var target = page.Surface.InputHitTest(point) as DependencyObject;
                while (target != null && target != input) target = VisualTreeHelper.GetParent(target);
                if (target == null) throw new Exception($"{input.Name} cannot be dragged.");
            }
        }
        bool Centered(int h, int g) =>
            GetWindowRect(tray, out var pos) && Math.Abs(pos.Top + pos.Bottom - 2 * (original.Bottom - Pixels(g)) + Pixels(h)) <= 1;
        void Verify(DockOptions expected)
        {
            VerifyPreview(expected);
            if (!Centered(expected.Height, expected.Gap)) throw new Exception("Incorrect Dock position.");
            if (!SystemParametersInfoW(0x30, 0, out var area, 0) ||
                area.Bottom > original.Bottom - Pixels(expected.Height) - Pixels(expected.Gap))
                throw new Exception("Dock not reserved.");
            if (new UserSettings(file).Dock != expected) throw new Exception("Incorrect saved Dock dimensions.");
            Console.WriteLine($"PASS {expected}, work bottom {area.Bottom}");
        }
        click("Dock");
        for (int i = 0; i < 100 && !status.Text.StartsWith("已应用"); i++) await Task.Delay(50);
        if (!status.Text.StartsWith("已应用")) throw new Exception(status.Text);
        await Task.Delay(400);
        Verify(new DockOptions());
        int misses = 0;
        for (int i = 0; i <= 32; i++)
        {
            size.Value = 40 + i;
            gap.Value = 16 + i;
            await Task.Delay(16);
            if (!Centered(40 + i, 16 + i)) misses++;
        }
        Console.WriteLine($"During rapid drag: {misses}/33 missed positions.");
        if (misses > 3) throw new Exception("Live taskbar tracking is falling behind.");
        radius.Value = 36;
        await Task.Delay(480);
        Verify(new(72, 36, 48));
        click("Acrylic");
        await Task.Delay(400);
        if (size.IsVisible || !GetWindowRect(tray, out var normal) || !normal.Equals(original) ||
            !SystemParametersInfoW(0x30, 0, out var interim, 0) || !interim.Equals(work))
            throw new Exception("Mode change did not restore the taskbar.");
        click("Dock");
        await Task.Delay(400);
        Verify(new(72, 36, 48));
        size.Value = 40;
        gap.Value = 0;
        await Task.Delay(480);
        Verify(new(40, 20, 0));
        if (!win.Settings.TrySave(true)) throw new IOException("Could not enable tray.");
        size.Value = 54;
        if (radius.Value != 20) throw new Exception("Radius unexpectedly increased with height.");
        gap.Value = 24;
        radius.Value = 0;
        await Task.Delay(480);
        Verify(new(54, 0, 24));
        win.Close();
        await Task.Delay(300);
        if (win.IsVisible || !Centered(54, 24)) throw new Exception("Lost Dock while in tray.");
        if (!new UserSettings(file).CloseToTray) throw new Exception("Lost tray preference.");
        gap.Value = 22;
        win.TrayIcon!.ContextMenuStrip!.Items[2].PerformClick();
        await Task.Delay(450);
        if (!GetWindowRect(tray, out var restored) || !restored.Equals(original) ||
            !SystemParametersInfoW(0x30, 0, out var reset, 0) || !reset.Equals(work))
            throw new Exception("Failed to restore work area after tray exit.");
        if (new UserSettings(file).Dock.Gap != 22) throw new Exception("Pending changes lost during exit.");
        Console.WriteLine("PASS restored taskbar and work area after tray exit.");
    }

    static async Task CheckDock(Window pattern, nint tray, Bounds bounds, Action<string> click,
                                Slider slider, TextBlock status, string? output, TaskbarPage page, string settings)
    {
        int width = bounds.Right - bounds.Left;
        int Pixels(int value) => (int)Math.Round(value * GetDpiForWindow(tray) / 96d);
        int height = Pixels(136);
        var capture = bounds;
        capture.Top = bounds.Bottom - height;
        if (!SystemParametersInfoW(0x30, 0, out var work, 0)) throw new Exception("Cannot measure work area.");
        pattern.Content = new Border
        {
            Background = new LinearGradientBrush(Color.FromRgb(29, 53, 95), Color.FromRgb(80, 58, 135), 0)
        };
        if (!SetWindowPos(new WindowInteropHelper(pattern).Handle, tray, bounds.Left, capture.Top,
                          width, height, 16))
            throw new InvalidOperationException("Unable to place Dock test background.");

        async Task<byte[]> Read(int pause, string? path = null)
        {
            await Task.Delay(pause);
            var image = Capture(capture, bounds.Left, width);
            if (path != null)
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(image));
                using var file = File.Create(path);
                png.Save(file);
            }
            var data = new byte[width * height * 4];
            image.CopyPixels(data, width * 4, 0);
            return data;
        }

        click("Clear");
        for (int i = 0; i < 100 && !status.Text.StartsWith("已应用"); ++i) await Task.Delay(50);
        var clear = await Read(500);
        click("Dock");
        slider.Value = 0;
        var dock = await Read(1100);
        if (!status.Text.StartsWith("已应用")) throw new InvalidOperationException(status.Text);

        // Count bright pixels on a scanline above the running icon indicators.
        int Bright(byte[] data, int y, int start, int end)
        {
            int count = 0;
            for (int i = start; i < end; ++i) if (data[(width * y + i) * 4 + 1] > 200) ++count;
            return count;
        }
        int row = height - Pixels(48 + 14 - 8);
        int Apps(byte[] data) => Bright(data, row, width / 5, width * 4 / 5);
        int Tray(byte[] data) => Bright(data, row, width * 4 / 5, width);
        Console.WriteLine($"Apps={Apps(dock)}, tray={Tray(dock)}, lower edge={Bright(dock, height - 1, 0, width)}");
        if (Apps(dock) < Apps(clear) + 80 || Tray(dock) < Tray(clear) + 40 || Bright(dock, height - 1, 0, width) > 15)
            throw new InvalidOperationException("Dock islands or desktop margin missing. Check display layout and theme.");

        var extra = new Window
        {
            Title = "WinArk temporary task",
            Width = 100,
            Height = 60,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Style = null,
            ShowInTaskbar = true,
            ShowActivated = false,
            Opacity = 0
        };
        try
        {
            extra.Show();
            var expanded = await Read(1900);
            Console.WriteLine($"With extra window: {Apps(expanded)}");
            if (Apps(expanded) < Apps(dock) + 15) throw new InvalidOperationException("Dock did not grow.");
        }
        finally { extra.Close(); }

        var restored = await Read(1900);
        if (Math.Abs(Apps(dock) - Apps(restored)) > 10) throw new InvalidOperationException("Dock did not shrink.");
        Slider Control(string name) => page.Surface.Children.OfType<Slider>().Single(s => s.Name == name);
        var size = Control("DockHeight");
        var radius = Control("DockRadius");
        var gap = Control("DockGap");
        async Task<int> CheckGeometry(int h, int r, int g)
        {
            size.Value = h;
            radius.Value = r;
            gap.Value = g;
            var sample = await Read(520);
            if (!status.Text.StartsWith("已应用")) throw new Exception(status.Text);
            if (new UserSettings(settings).Dock != new DockOptions(h, r, g)) throw new Exception("Dock settings did not persist.");
            int expected = bounds.Bottom - Pixels(h) - Pixels(g);
            if (!GetWindowRect(tray, out var actual) || Math.Abs(actual.Top + actual.Bottom - 2 * expected - Pixels(h)) > 1)
                throw new Exception("Taskbar icons did not move with the Dock.");
            if (!SystemParametersInfoW(0x30, 0, out var area, 0) || area.Bottom > expected)
                throw new Exception("Maximized windows can cover the Dock.");
            var bright = Enumerable.Range(0, height).Where(y => Bright(sample, y, width / 5, width * 4 / 5) > 100).ToArray();
            if (bright.Length == 0) throw new Exception("Dock not visible.");
            int measured = bright.Last() - bright.First() + 1;
            int margin = height - 1 - bright.Last();
            int edge = Bright(sample, bright.First() + 1, width / 5, width * 4 / 5);
            Console.WriteLine($"Height={h}, radius={r}, gap={g}: measured {measured}px, margin {margin}px, edge {edge}px, work bottom {area.Bottom}");
            if (Math.Abs(measured - Pixels(h)) > 1 || Math.Abs(margin - Pixels(g)) > 1)
                throw new Exception("Dock height or gap is incorrect.");
            return edge;
        }
        int square = await CheckGeometry(72, 0, 48);
        int pill = await CheckGeometry(72, 36, 48);
        if (square - pill < Pixels(20)) throw new Exception("Changing radius did not round corners.");
        size.Value = 40;
        if (radius.Value != 20 || radius.Maximum != 20) throw new Exception("Radius did not adapt to height.");
        await CheckGeometry(40, 20, 0);
        for (int i = 1; i <= 30; i++)
        {
            gap.Value = i;
            size.Value = 40 + i;
            await Task.Delay(12);
        }
        await CheckGeometry(70, 20, 30);
        await CheckGeometry(48, 20, 14);
        slider.Value = 100;
        if (Math.Abs(Apps(await Read(450)) - Apps(clear)) > 10) throw new InvalidOperationException("Dock did not clear.");
        slider.Value = 25;
        await Read(600, output);
        click("Acrylic");
        slider.Value = 0;
        row = height - (bounds.Bottom - bounds.Top) + Pixels(8);
        if (Apps(await Read(450)) < width * .55) throw new InvalidOperationException("Acrylic did not return to full width.");
        if (!GetWindowRect(tray, out var normal) || !normal.Equals(bounds) ||
            !SystemParametersInfoW(0x30, 0, out var reset, 0) || !reset.Equals(work))
            throw new Exception("Taskbar position or work area was not restored.");
        click("Default");
        Console.WriteLine("Dock layout, reflow, transparency and mode switching passed.");
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--launch-probe", var id] && Guid.TryParseExact(id, "N", out _))
        {
            using var signal = EventWaitHandle.OpenExisting(@"Local\WinArk.LauncherCheck." + id);
            signal.Set();
            return 0;
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources = new ResourceDictionary { Source = new Uri("pack://application:,,,/WinArk;component/Theme.xaml") };
        var settings = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"WinArk-Check-{Guid.NewGuid():N}.json");
        if (args is ["--preferences"])
            File.WriteAllText(settings, """
                {"CloseToTray":true,"Dock":{"Height":46,"Radius":16,"Gap":8},
                 "Launcher":{"Enabled":false,"Applications":[],"Folders":[],"Transparency":58}}
                """);
        var pattern = Backdrop();
        var win = new MainWindow(settings) { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
        async Task Run()
        {
            await Task.Delay(300);
            var page = Find<TaskbarPage>(win) ?? throw new Exception("Taskbar page missing");
            var children = page.Surface.Children.Cast<FrameworkElement>();
            var slider = children.OfType<Slider>().Single(s => s.Name == "Transparency");
            var status = children.OfType<TextBlock>().Single(b => b.Name == "TaskbarStatus");
            void Click(string name) => children.Single(c => c.Name == "Mode" + name).RaiseEvent(
                new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });

            if (args is ["--startup-check"])
            {
                await CheckStartup(win, settings);
                return;
            }
            if (args is ["--preferences"])
            {
                await CheckPreferences(win, settings);
                return;
            }
            if (args is ["--glass-drag"])
            {
                await CheckGlassDrag(win, settings);
                return;
            }
            if (args is ["--glass", ..])
            {
                await CheckGlass(win, pattern, settings, args.ElementAtOrDefault(1));
                return;
            }
            if (args is ["--launcher" or "--launcher-live", ..])
            {
                await CheckLauncher(win, settings, args.ElementAtOrDefault(1), args[0] == "--launcher-live");
                return;
            }
            if (args is ["--layout", ..])
            {
                await CheckLayout(win, page, Click, pattern, args.ElementAtOrDefault(1));
                return;
            }
            if (args is ["--monitor" or "--monitor-timing", ..])
            {
                await CheckMonitor(win, settings, args.ElementAtOrDefault(1), args[0] == "--monitor-timing");
                return;
            }
            if (args is ["--tray"])
            {
                await CheckTray(win, page, settings);
                return;
            }
            var tray = FindWindow("Shell_TrayWnd", null);
            if (!GetWindowRect(tray, out var r) || r.Bottom - r.Top is < 30 or > 110 || r.Right < X + Width)
                throw new InvalidOperationException("Unsupported taskbar layout for the test pattern.");
            if (args is ["--placement"])
            {
                await CheckPlacement(win, page, tray, r, Click, status, settings);
                return;
            }
            var handle = new WindowInteropHelper(pattern).Handle;
            if (!SetWindowPos(handle, tray, X, r.Top - 60, Width, 60 + r.Bottom - r.Top, 16))
                throw new InvalidOperationException("Unable to position test pattern.");


            if (args is ["--dock-check", ..])
            {
                await CheckDock(pattern, tray, r, Click, slider, status, args.ElementAtOrDefault(1), page, settings);
                return;
            }

            if (args is ["--focus" or "--focus-live", ..])
            {
                if (args[0] == "--focus")
                {
                    Click("Acrylic");
                    slider.Value = args.Length > 2 ? int.Parse(args[2]) : 55;
                    for (int i = 0; i < 100 && !status.Text.StartsWith("已应用"); ++i)
                        await Task.Delay(50);
                    if (!status.Text.StartsWith("已应用"))
                        throw new InvalidOperationException(status.Text);
                }
                await CheckFocus(tray, r, args.ElementAtOrDefault(1));
                return;
            }

            async Task<int> Measure(string name)
            {
                await Task.Delay(480);
                var image = Capture(r);
                Samples.Add((name, image));
                int Pixel(int x, int y)
                {
                    var pixel = new byte[4];
                    image.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
                    return pixel[1];
                }
                int Contrast(int y) => Pixel(60, y) - Pixel(20, y);
                int contrast = Contrast(15);
                Console.WriteLine($"{name}  contrast={contrast}  {status.Text}");

                return contrast;
            }

            int original = await Measure("初始");
            Click("Clear");
            for (int i = 0; i < 100 && status.Text.Contains("连接系统任务栏…"); i++) await Task.Delay(50);
            int clear = await Measure("透明");
            Click("Acrylic");
            slider.Value = 0;
            int opaque = await Measure("亚克力   0%");
            slider.Value = 35;
            int medium = await Measure("亚克力   35%");
            // Rapid changes must finish at the last value, without an Apply button.
            for (int step = 36; step <= 65; step++)
            {
                slider.Value = step;
                await Task.Delay(10);
            }
            int light = await Measure("亚克力   65%");
            slider.Value = 100;
            int transparent = await Measure("亚克力   100%");
            Click("Default");
            int reset = await Measure("切回初始");
            Click("Clear");
            await Task.Delay(250);
            if (!win.Settings.TrySave(true)) throw new IOException("Cannot enable tray for test.");
            win.Close();
            int hidden = await Measure("隐藏到托盘");
            win.TrayIcon!.ContextMenuStrip!.Items[2].PerformClick();
            int closed = await Measure("托盘退出");
            if (args.Length == 1) Save(args[0]);
            if (!(original < 100 && clear > 235 && opaque < 12 && medium > opaque + 15 &&
                light > medium + 25 && transparent > 235 && hidden > 235 && Math.Abs(reset - original) < 8 && Math.Abs(closed - original) < 8))
                throw new InvalidOperationException("Taskbar contrast or restoration check failed.");
        }

        win.Loaded += async (_, _) =>
        {
            int exit = 0;
            try { await Run(); }
            catch (Exception e) { Console.Error.WriteLine(e); exit = 1; }
            finally { if (!win.IsExiting) { win.IsExiting = true; win.Close(); } pattern.Close(); File.Delete(settings); app.Shutdown(exit); }
        };
        if (args is not ["--startup-check" or "--preferences" or "--tray" or "--monitor" or "--monitor-timing" or "--layout" or "--placement" or "--launcher" or "--launcher-live" or "--glass" or "--glass-drag", ..]) pattern.Show();
        return app.Run(win);
    }
}
