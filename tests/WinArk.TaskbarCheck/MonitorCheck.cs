using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace WinArk.TaskbarCheck;

internal static partial class Program
{
    private static async Task CheckMonitor(MainWindow win, string file, string? output, bool timing)
    {
        static void Check(bool success, string name)
        {
            if (!success) throw new Exception(name);
            Console.WriteLine("PASS " + name);
        }

        Check(CpuThermalZone.Celsius(@"ACPI\ThermalZone\CPUZ_0", 3182) is > 44.9 and < 45.1 &&
              CpuThermalZone.Celsius(@"ACPI\ThermalZone\TZ00_0", 3182) == null &&
              CpuThermalZone.Celsius("GPU", 3100) == null && CpuThermalZone.Celsius("CPU", 0) == null,
              "Accept only identifiable CPU zones with plausible temperatures");
        var old = new HardwareSample(0, 100, 200, [new(1, "Test", 45, [200, 300])], true);
        var gpu = new GraphicsSample(1, "Test", 45, [6000200, 5000300]);
        var now = new HardwareSample(Stopwatch.Frequency, 175, 300, [gpu], true);
        Check(now.CpuUsageSince(old) == 25 && now.GpuUsageSince(old, gpu) == 60 &&
              now.GpuUsageSince(old, gpu with { Id = 2 }) == null, "Counter deltas, busiest engine and device changes");
        Check(win.TrayIcon?.Visible == true && win.IsVisible, "Visible window keeps its tray icon");
        win.Close();

        var hidden = new MainWindow(file) { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
        hidden.StartInTray();
        try
        {
            var icon = hidden.TrayIcon!;
            void Click(int clicks)
            {
                // Exercise the same down/up processing as the Windows tray callback.
                // NotifyIcon supplies Clicks=0 on MouseClick and suppresses the
                // final MouseClick after a double-click.
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                typeof(Forms.NotifyIcon).GetMethod("WmMouseDown", flags)!
                    .Invoke(icon, [Forms.MouseButtons.Left, clicks]);
                typeof(Forms.NotifyIcon).GetMethod("WmMouseUp", flags)!
                    .Invoke(icon, [Forms.MouseButtons.Left]);
            }
            Check(icon.Visible && !hidden.IsVisible && !hidden.IsLoaded, "Startup creates the icon without opening the app");
            if (timing)
            {
                await MeasureMonitor(hidden, () => Click(1));
                return;
            }
            Click(1);
            var card = hidden.MonitorCard ?? throw new Exception("No monitor window");
            bool flashed = card.IsVisible;
            void TrackVisibility(object sender, System.Windows.DependencyPropertyChangedEventArgs e) => flashed |= card.IsVisible;
            card.IsVisibleChanged += TrackVisibility;
            await Task.Delay(30);
            Click(2);
            await Task.Delay(180);
            card.IsVisibleChanged -= TrackVisibility;
            Check(hidden.IsVisible && icon.Visible && !flashed && !card.Monitoring, "Fast double click opens the app without flashing the card");
            hidden.Hide();
            Click(1);
            for (int i = 0; !card.IsVisible && i < 60; i++) await Task.Delay(10);
            Check(card.IsVisible && !hidden.IsVisible, "First click shows the panel");
            Click(2);
            await Task.Delay(100);
            Check(hidden.IsVisible && !card.IsVisible && !card.Monitoring, "Slower double click switches from the card to the app");
            hidden.Hide();
            Click(1);
            for (int i = 0; i < 100 && hidden.MonitorCard?.SampleCount is not >= 2; ++i) await Task.Delay(60);
            Check(card.IsVisible && card.Monitoring && card.SampleCount >= 2 && !hidden.IsVisible, "Single click starts live samples without opening the main window");
            foreach (DeviceReading row in card.Devices.Items)
            {
                Console.WriteLine($"{row.Kind}  {row.Model}  {row.UsageText}  {row.TemperatureText}");
                Check(row.Usage is null or (>= 0 and <= 100), "Utilization in range");
                if (row.Kind == "CPU") Check(row.Usage != null, "CPU time reported");
            }
            Check(card.GpuError.Visibility != System.Windows.Visibility.Visible, "Native graphics counters loaded");
            if (output != null)
            {
                card.UpdateLayout();
                var image = new RenderTargetBitmap((int)card.ActualWidth, (int)card.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                image.Render(card);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using var stream = File.Create(output);
                encoder.Save(stream);
            }
            Click(1);
            int count = card.SampleCount;
            await Task.Delay(1100);
            Check(!card.IsVisible && !card.Monitoring && card.SampleCount == count, "Second single click hides the card and stops sampling");

            // An unresponsive sensor must not hold up the first frame. Closing
            // during its query must prevent a late update in the next session.
            var delayed = new TaskCompletionSource<HardwareSample>(TaskCreationOptions.RunContinuationsAsynchronously);
            var presentation = card.PresentAsync(Forms.Cursor.Position, Task.FromResult(old), delayed.Task);
            Check(card.IsVisible && card.SampleCount == 0 && card.Devices.Items.Cast<DeviceReading>().All(d => d.Usage == null),
                "Shows a pending reading without blocking on hardware or reusing stale utilization");
            card.Hide();
            await presentation.WaitAsync(TimeSpan.FromSeconds(1));
            delayed.SetResult(now);
            await Task.Delay(50);
            Check(!card.Monitoring && card.SampleCount == 0, "Late readings discarded after hiding");
            Click(1);
            for (int i = 0; i < 65 && !card.IsVisible; i++) await Task.Delay(50);
            Check(card.IsVisible, "Panel can reopen");
            icon.ContextMenuStrip!.Items[2].PerformClick();
            Check(hidden.IsExiting && hidden.TrayIcon == null && !card.Monitoring && !card.IsVisible, "Exit closes panel and removes the icon");
        }
        finally
        {
            if (!hidden.IsExiting) { hidden.IsExiting = true; hidden.Close(); }
        }
    }

    private static async Task MeasureMonitor(MainWindow window, Action click)
    {
        Console.WriteLine($"Double-click interval {Forms.SystemInformation.DoubleClickTime} ms");
        await Task.Delay(300);
        for (int attempt = 1; attempt <= 6; attempt++)
        {
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            double? frame = null;
            var elapsed = new Stopwatch();
            void Render(object? sender, EventArgs e)
            {
                if (window.MonitorCard is not { IsVisible: true, ActualHeight: > 0 } card) return;
                frame ??= elapsed.Elapsed.TotalMilliseconds;
                if (card.SampleCount == 0 || card.Devices.Items.OfType<DeviceReading>().First().Usage == null) return;
                elapsed.Stop();
                ready.TrySetResult();
            }
            CompositionTarget.Rendering += Render;
            try
            {
                elapsed.Start();
                click();
                await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Console.WriteLine($"Open {attempt}: first WPF frame {frame:F1} ms, first usage {elapsed.Elapsed.TotalMilliseconds:F1} ms");
            }
            finally { CompositionTarget.Rendering -= Render; }
            await Task.Delay(80);
            click();
            await Task.Delay(350);
            if (window.MonitorCard is not { IsVisible: false, Monitoring: false })
                throw new Exception("Card still active between measurements");
        }
        var capture = Stopwatch.StartNew();
        await Task.Run(() => { for (int i = 0; i < 10; i++) HardwareSample.Capture(); });
        Console.WriteLine($"Mean hardware sample {capture.Elapsed.TotalMilliseconds / 10:F2} ms");
    }
}
