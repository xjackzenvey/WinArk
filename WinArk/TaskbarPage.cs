using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Automation;

namespace WinArk;

public sealed class TaskbarPage : UserControl
{
    const string Blue = "#245FE5", Ink = "#17243D", Muted = "#637088";
    static Brush Paint(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    T Place<T>(T element, double x, double y) where T : FrameworkElement
    {
        Canvas.SetLeft(element, x - 206);
        Canvas.SetTop(element, y - 40);
        Surface.Children.Add(element);
        return element;
    }
    Border Box(double x, double y, double w, double h, string fill, int radius = 10) =>
        Place(new Border { Width = w, Height = h, Background = Paint(fill), CornerRadius = new(radius) }, x, y);
    TextBlock Label(string value, int x, int y, int size = 14, string color = Ink, bool bold = false) =>
        Place(new TextBlock
        {
            Text = value,
            FontSize = size,
            Foreground = Paint(color),
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            IsHitTestVisible = false
        }, x, y);
    TextBlock DrawIcon(string glyph, int x, int y, int size = 18, string color = Ink)
    {
        var text = Label(glyph, x, y, size, color);
        text.FontFamily = new FontFamily("Segoe Fluent Icons");
        return text;
    }
    static void ActionArea(Border area, Action click)
    {
        area.Cursor = Cursors.Hand;
        area.MouseLeftButtonUp += (_, _) => click();
    }
    internal readonly Canvas Surface = new() { Width = 814, Height = 664, Background = Paint("#F5F7FC") };

    public TaskbarPage()
    {
        Content = new Viewbox { Child = Surface, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top };
        Background = Surface.Background;
        Loaded += InitializePage;
    }

    private void InitializePage(object sender, RoutedEventArgs e)
    {
        Loaded -= InitializePage;
        var window = (MainWindow)Window.GetWindow(this);
        Label("任务栏", 244, 52, 30, Ink, true);
        Label("效果预览", 887, 68, 14, Muted);
        DrawIcon("\uE7B3", 863, 71, 16, Muted);
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Web", "Wallpaper", "Windows", "img0.jpg");
        Brush wallpaper = File.Exists(file) ? new ImageBrush(new BitmapImage(new Uri(file))) { Stretch = Stretch.UniformToFill } : Paint("#BFD7FF");
        var scene = Box(244, 111, 738, 204, "White");
        scene.Name = "PreviewScene";
        scene.Background = wallpaper;
        var blur = Box(244, 111, 738, 204, "Transparent");
        blur.Background = wallpaper;
        blur.Effect = new BlurEffect { Radius = 22 };
        blur.Clip = new RectangleGeometry(new Rect(0, 157, 738, 47));
        var bar = Box(244, 268, 738, 47, "White");
        bar.CornerRadius = new(0, 0, 10, 10);
        var left = Box(256, 294, 80, 35, "Transparent", 18);
        var center = Box(501, 291, 224, 41, "Transparent", 17);
        center.Name = "DockPreview";
        var right = Box(789, 294, 181, 35, "Transparent", 18);
        Border[] islands = [left, center, right];
        int firstIcon = Surface.Children.Count;
        var weatherIcon = DrawIcon("\uE753", 267, 301, 21, "#F7A716");
        var weatherText = Label("23°", 296, 302);
        string[] icons = ["\uE782", "\uE721", "\uE8B7", "\uE774", "\uE713"];
        string[] colors = ["#087DED", Ink, "#DD9300", "#0489A9", "#455770"];
        for (int i = 0; i < 4; i++) Box(520 + i % 2 * 11, 305 + i / 2 * 11, 9, 9, "#0683F5", 0);
        for (int i = 1; i < 5; i++) DrawIcon(icons[i], 520 + i * 41, 305, 21, colors[i]);
        DrawIcon("\uE70E", 803, 309, 13);
        DrawIcon("\uE701", 831, 307, 16);
        DrawIcon("\uE767", 856, 307, 16);
        Label("10:24", 920, 298, 12);
        Label("2026/12/30", 887, 315, 12);
        var iconShift = new TranslateTransform();
        foreach (UIElement element in Surface.Children.Cast<UIElement>().Skip(firstIcon))
            element.RenderTransform = iconShift;
        Label("任务栏样式", 244, 331, 18, Ink, true);
        string[] modes = ["初始", "透明", "亚克力", "悬浮 Dock"];
        string[] hints = ["系统默认外观", "显示任务栏后方内容", "磨砂玻璃效果", "圆角分区，自适应宽度"];
        string[] symbols = ["\uE7F4", "\uE7B3", "\uE81E", "\uE8A1"];
        Border[] cards = new Border[modes.Length], dots = new Border[modes.Length];
        for (int i = 0; i < modes.Length; i++)
        {
            int x = 244 + i * 187;
            cards[i] = Box(x, 370, 177, 96, "White");
            cards[i].Name = $"Mode{(TaskbarStyle)i}";
            DrawIcon(symbols[i], x + 15, 388, 20, Blue);
            Label(modes[i], x + 43, 386, 15, Ink, true);
            Label(hints[i], x + 15, 429, 13, Muted);
            dots[i] = Box(x + 147, 390, 16, 16, "White", 8);
            dots[i].IsHitTestVisible = false;
        }
        var panel = Box(244, 482, 738, 154, "White");
        panel.BorderThickness = new(1);
        panel.BorderBrush = Paint("#E0E5EF");
        var divider = Box(613, 498, 1, 122, "#E0E5EF", 0);
        bool snapshot = window.IsSnapshot;
        var taskbar = window.Taskbar;
        var status = Label(taskbar.Status, 269, 654, 13, Muted);
        status.Name = "TaskbarStatus";
        int current = 0;
        bool hasWeather = taskbar.HasWeather;
        taskbar.StatusChanged += text => status.Text = text;
        var options = window.Settings.Dock;
        var initial = window.InitialTaskbar;
        var save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        bool changing = false;

        (Slider Input, Action<bool, bool> Show) Control(string name, string caption,
            int x, int y, int min, int max, int value, string unit)
        {
            int start = Surface.Children.Count;
            double length = 304;
            Label(caption, x, y, 14, Ink, true);
            var text = Label("", x + 232, y, 14, Blue, true);
            text.TextAlignment = TextAlignment.Right;
            text.Width = 82;
            var input = Place(new Slider
            {
                Background = Brushes.Transparent,
                Name = name,
                Width = length + 20,
                Height = 30,
                Minimum = min,
                Maximum = max,
                Value = value,
                IsSnapToTickEnabled = true,
                TickFrequency = 1,
                Opacity = 0,
                Cursor = Cursors.Hand
            }, x - 5, y + 23);
            AutomationProperties.SetName(input, caption);
            void Seek(MouseEventArgs e)
            {
                double progress = Math.Clamp((e.GetPosition(input).X - 10) / length, 0, 1);
                input.Value = Math.Round(input.Minimum + progress * (input.Maximum - input.Minimum));
            }
            input.PreviewMouseLeftButtonDown += (_, e) =>
            {
                input.Focus();
                input.CaptureMouse();
                Seek(e);
                e.Handled = true;
            };
            input.PreviewMouseMove += (_, e) =>
            {
                if (input.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) Seek(e);
            };
            input.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (!input.IsMouseCaptured) return;
                Seek(e);
                input.ReleaseMouseCapture();
                e.Handled = true;
            };
            var track = Box(x + 5, y + 36, length, 4, "#D4DBE8", 2);
            track.IsHitTestVisible = false;
            var fill = Box(x + 5, y + 36, 0, 4, Blue, 2);
            var thumb = Box(x - 5, y + 28, 20, 20, Blue, 10);
            thumb.BorderBrush = Brushes.White;
            thumb.BorderThickness = new(4);
            thumb.Effect = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 1, Opacity = .3 };
            fill.IsHitTestVisible = thumb.IsHitTestVisible = false;
            var pieces = Surface.Children.Cast<UIElement>().Skip(start).ToArray();
            void Show(bool visible, bool enabled)
            {
                length = current == (int)TaskbarStyle.Dock ? 304 : 676;
                track.Width = length;
                input.Width = length + 20;
                Canvas.SetLeft(text, Canvas.GetLeft(input) + length - 67);
                foreach (var piece in pieces) piece.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                input.IsEnabled = enabled && visible;
                text.Text = enabled ? $"{input.Value:0}{unit}" : "—";
                fill.Width = enabled ? length * (input.Value - input.Minimum) / (input.Maximum - input.Minimum) : 0;
                Canvas.SetLeft(thumb, Canvas.GetLeft(input) + fill.Width);
                thumb.Visibility = visible && enabled ? Visibility.Visible : Visibility.Collapsed;
            }
            return (input, Show);
        }

        var opacity = Control("Transparency", "玻璃透明度", 269, 497, 0, 100, initial.Transparency, "%");
        var height = Control("DockHeight", "Dock 高度", 639, 497, DockOptions.MinHeight, DockOptions.MaxHeight, options.Height, " px");
        var radius = Control("DockRadius", "圆角大小", 269, 565, 0, options.Height / 2, options.Radius, " px");
        var gap = Control("DockGap", "底部间距", 639, 565, 0, DockOptions.MaxGap, options.Gap, " px");
        var slider = opacity.Input;
        // Flush only edits made by this page. Its cached controls may outlive
        // a newer settings update while WinArk is hidden in the tray.
        var lastSaved = (window.Settings.Taskbar, window.Settings.Dock);
        void SaveAppearance()
        {
            save.Stop();
            if (snapshot) return;
            var appearance = new TaskbarOptions((TaskbarStyle)current, (int)slider.Value);
            if (lastSaved == (appearance, options)) return;
            if (window.Settings.TrySaveTaskbar(appearance, options))
                lastSaved = (appearance, options);
            else
                status.Text = "无法保存任务栏设置。请检查设置文件夹的写入权限。";
        }
        save.Tick += (_, _) => SaveAppearance();
        window.Closing += (_, _) => SaveAppearance();
        // Restoring Explorer on exit must not change the style selected in WinArk.
        window.Closed += (_, _) => SaveAppearance();
        var note = Label("选择「悬浮 Dock」可调整高度、圆角和底部间距。", 269, 585, 13, Muted);
        void DrawPreview()
        {
            bool dock = current == (int)TaskbarStyle.Dock;
            bool glass = current is (int)TaskbarStyle.Acrylic or (int)TaskbarStyle.Dock;
            double transparency = slider.Value / 100;
            blur.Visibility = glass ? Visibility.Visible : Visibility.Hidden;
            blur.Opacity = 1 - transparency * transparency;
            var tint = new SolidColorBrush(Color.FromArgb(
                (byte)(255 * (1 - transparency) * (1 - transparency) * blur.Opacity), 242, 246, 252));
            bar.Visibility = dock ? Visibility.Hidden : Visibility.Visible;
            bar.Background = current switch { 0 => Paint("#EBEFF7"), 1 => Brushes.Transparent, _ => tint };
            double midY = dock ? 315 - options.Gap - options.Height / 2d : 291.5;
            iconShift.Y = midY - 315.5;
            var clip = new GeometryGroup();
            foreach (var island in islands)
            {
                bool visible = dock && (island != left || hasWeather);
                island.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
                if (!visible) continue;
                island.Height = options.Height;
                island.CornerRadius = new CornerRadius(options.Radius);
                Canvas.SetTop(island, midY - options.Height / 2d - 40);
                island.Background = tint;
                island.BorderBrush ??= Paint("#ADFFFFFF");
                island.BorderThickness = new(transparency == 1 ? 0 : 1);
                var bounds = new Rect(Canvas.GetLeft(island) - Canvas.GetLeft(blur),
                    Canvas.GetTop(island) - Canvas.GetTop(blur), island.Width, island.Height);
                clip.Children.Add(new RectangleGeometry(bounds, island.CornerRadius.TopLeft, island.CornerRadius.TopLeft));
            }
            blur.Clip = dock ? clip : new RectangleGeometry(new Rect(0, 157, 738, 47));
            weatherText.Visibility = weatherIcon.Visibility = !dock || hasWeather ? Visibility.Visible : Visibility.Hidden;
        }
        taskbar.DockWeatherChanged += visible => { hasWeather = visible; DrawPreview(); };
        void Refresh(bool apply = true)
        {
            bool adjustable = current is (int)TaskbarStyle.Acrylic or (int)TaskbarStyle.Dock;
            bool dock = current == (int)TaskbarStyle.Dock;
            opacity.Show(true, adjustable);
            height.Show(dock, dock);
            radius.Show(dock, dock);
            gap.Show(dock, dock);
            divider.Visibility = dock ? Visibility.Visible : Visibility.Collapsed;
            note.Visibility = dock ? Visibility.Collapsed : Visibility.Visible;
            DrawPreview();
            if (snapshot) status.Text = "效果预览";
            else if (apply) taskbar.Apply((TaskbarStyle)current, (int)slider.Value, options);
        }
        void Select(int mode, bool apply = true)
        {
            current = mode;
            for (int i = 0; i < modes.Length; i++)
            {
                bool active = i == mode;
                cards[i].Background = Paint(active ? "#EDF4FF" : "White");
                cards[i].BorderBrush = Paint(active ? Blue : "#DFE5EE");
                cards[i].BorderThickness = new(active ? 2 : 1);
                dots[i].BorderBrush = Paint(active ? Blue : "#AAB4C4");
                dots[i].BorderThickness = new(active ? 5 : 1);
            }
            Refresh(apply);
            SaveAppearance();
        }
        void Adjust()
        {
            Refresh();
            if (snapshot) return;
            save.Stop();
            save.Start();
        }
        slider.ValueChanged += (_, _) => Adjust();
        foreach (var control in new[] { height.Input, radius.Input, gap.Input })
            control.ValueChanged += (_, _) =>
            {
                if (changing) return;
                changing = true;
                int maxRadius = (int)height.Input.Value / 2;
                // Set the value first so WPF doesn't resurrect a larger
                // coerced radius if the user later raises the height.
                if (radius.Input.Value > maxRadius) radius.Input.Value = maxRadius;
                radius.Input.Maximum = maxRadius;
                options = new((int)height.Input.Value, (int)radius.Input.Value, (int)gap.Input.Value);
                changing = false;
                Adjust();
            };
        foreach (int index in Enumerable.Range(0, modes.Length)) ActionArea(cards[index], () => Select(index));
        Select((int)initial.Style, apply: false);
        DrawIcon("\uE946", 245, 657, 15, Muted);
    }
}
