using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinArk.TaskbarCheck;

internal static partial class Program
{
    static async Task CheckLayout(MainWindow win, TaskbarPage page, Action<string> select, Window backdrop, string? output)
    {
        // This is a WPF layout check. Never apply its sample styles to Explorer.
        win.Taskbar.Dispose();
        void Export(string name, BitmapSource? image = null)
        {
            if (output == null) return;
            Directory.CreateDirectory(output);
            if (image == null)
            {
                win.UpdateLayout();
                var target = new RenderTargetBitmap((int)win.Root.ActualWidth, (int)win.Root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                target.Render(win.Root);
                image = target;
            }
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(Path.Combine(output, $"{name}.png"));
            png.Save(file);
        }

        var scene = page.Surface.Children.OfType<Border>().Single(x => x.Name == "PreviewScene");
        var status = page.Surface.Children.OfType<TextBlock>().Single(x => x.Name == "TaskbarStatus");
        void ExportPreview(TaskbarStyle mode)
        {
            // Render the same area of the live WPF preview for every style.
            // The real taskbar may contain personal icons and notifications.
            const int height = 96;
            int width = (int)Math.Round(scene.ActualWidth);
            var origin = scene.TranslatePoint(new Point(0, scene.ActualHeight - height), win.Root);
            var brush = new VisualBrush(win.Root)
            {
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(origin, new Size(width, height))
            };
            var preview = new DrawingVisual();
            using (var drawing = preview.RenderOpen())
                drawing.DrawRectangle(brush, null, new Rect(0, 0, width, height));
            var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            target.Render(preview);
            Export($"bar-{mode.ToString().ToLowerInvariant()}", target);
        }

        foreach (var mode in Enum.GetValues<TaskbarStyle>())
        {
            select(mode.ToString());
            win.UpdateLayout();
            var surface = page.Surface;
            var cards = surface.Children.OfType<Border>().Where(b => b.Name.StartsWith("Mode")).ToArray();
            if (cards.Length != 4 || Math.Abs(scene.ActualWidth - surface.ActualWidth) > 1 ||
                Math.Abs(Canvas.GetLeft(cards[^1]) + cards[^1].ActualWidth - surface.ActualWidth) > 1)
                throw new Exception($"Preview or mode buttons misaligned after opening sidebar in {mode}");
            foreach (var item in surface.Children.OfType<FrameworkElement>().Where(i => i.IsVisible))
            {
                var pos = item.TranslatePoint(new Point(), surface);
                if (pos.X < -1 || pos.X + item.ActualWidth > surface.ActualWidth + 1 ||
                    pos.Y < -1 || pos.Y + item.ActualHeight > surface.ActualHeight + 1)
                    throw new Exception($"Clipped {item.GetType().Name} '{item.Name}' in {mode} at {pos}");
            }
            var inputs = page.Surface.Children.OfType<Slider>().Where(x => x.IsVisible).ToArray();
            int count = mode switch { TaskbarStyle.Dock => 4, TaskbarStyle.Acrylic => 1, _ => 0 };
            if (inputs.Length != count || status.IsVisible) throw new Exception($"Unexpected controls in {mode}");
            foreach (var slider in inputs)
            {
                var point = slider.TranslatePoint(new Point(slider.ActualWidth / 2, slider.ActualHeight / 2), page.Surface);
                if (point.Y <= Canvas.GetTop(scene) + scene.ActualHeight || point.Y >= page.Surface.Height)
                    throw new Exception($"Slider outside available space in {mode}");
                var hit = page.Surface.InputHitTest(point) as DependencyObject;
                while (hit != null && hit != slider) hit = VisualTreeHelper.GetParent(hit);
                if (hit == null) throw new Exception($"Obstructed slider {slider.Name}");

                var thumb = Find<Thumb>(slider) ?? throw new Exception($"Missing thumb for {slider.Name}");
                double original = slider.Value;
                foreach (bool end in new[] { false, true })
                {
                    slider.Value = end ? slider.Maximum : slider.Minimum;
                    win.UpdateLayout();
                    double x = thumb.TranslatePoint(new Point(), slider).X;
                    double expected = end ? slider.ActualWidth - thumb.ActualWidth : 0;
                    if (Math.Abs(x - expected) > 1)
                        throw new Exception($"{slider.Name} thumb out of sync at {slider.Value}");
                }
                slider.Value = original;
                win.UpdateLayout();
            }
            Export(mode.ToString());
            if (output != null) ExportPreview(mode);
            Console.WriteLine($"PASS {mode} preview and {count} sliders");
        }

        // A pane width change must reflow the page without scaling the text.
        double pane = win.Navigation.OpenPaneLength;
        double before = scene.ActualWidth;
        win.Navigation.OpenPaneLength = pane + 40;
        win.UpdateLayout();
        if (Math.Abs(before - scene.ActualWidth - 40) > 1 ||
            Math.Abs(scene.ActualWidth - page.Surface.ActualWidth) > 1)
            throw new Exception("Taskbar page did not reflow with the navigation pane");
        win.Navigation.OpenPaneLength = pane;
        win.UpdateLayout();
        Console.WriteLine("PASS taskbar reflow and slider endpoints");

        win.Navigation.Navigate(typeof(LauncherPage));
        await Task.Delay(200);
        var launch = Find<LauncherPage>(win) ?? throw new Exception("Launcher not loaded.");
        await win.Launcher.Index.Ready;
        if (!launch.EmptyState.IsVisible || launch.Total.IsVisible) throw new Exception("Unexpected empty state");
        launch.AddSources([Path.Combine(Environment.SystemDirectory, "notepad.exe")]);
        await win.Launcher.Index.Ready;
        win.UpdateLayout();
        if (launch.EmptyState.IsVisible || !launch.SourcesScroll.IsVisible || launch.Sources.Items.Count != 1)
            throw new Exception("Custom source did not replace drop target");
        Export("sources");
        Console.WriteLine("PASS empty and populated search sources");

        if (output == null) return;
        var area = SystemParameters.WorkArea;
        backdrop.Width = 790;
        backdrop.Height = 560;
        backdrop.Left = area.Left + (area.Width - backdrop.Width) / 2;
        backdrop.Top = area.Top + Math.Min(area.Height * .25, Math.Max(0, area.Height - 560)) - 24;
        backdrop.Topmost = true;
        backdrop.Content = new Border { Background = launch.Wallpaper.Background };
        backdrop.Show();
        await Task.Delay(150);
        win.Launcher.OpenSearch();
        var search = win.Launcher.Search!;
        search.Query.Text = "计算器";
        await search.Pending;
        await Task.Delay(400);
        if (!search.IsVisible || !GetWindowRect(new WindowInteropHelper(search).Handle, out var bounds))
            throw new Exception("Search window unavailable");
        Export("search", Capture(bounds, bounds.Left, bounds.Right - bounds.Left));
        search.Hide();
    }
}
