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
    const string Blue = "#245FE5", Ink = "#17243D";
    static Brush Paint(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    T Place<T>(T element, double x, double y) where T : FrameworkElement
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        Surface.Children.Add(element);
        return element;
    }
    Border Box(double x, double y, double w, double h, string fill, int radius = 10) =>
        Place(new Border { Width = w, Height = h, Background = Paint(fill), CornerRadius = new(radius) }, x, y);
    TextBlock Label(string value, double x, double y, string style = "SettingLabel") =>
        Place(new TextBlock
        {
            Text = value, Style = (Style)FindResource(style), IsHitTestVisible = false
        }, x, y);
    TextBlock DrawIcon(string glyph, double x, double y, int size = 18, string color = Ink) =>
        Place(new TextBlock
        {
            Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = size,
            Foreground = Paint(color), IsHitTestVisible = false
        }, x, y);

    static void ActionArea(Border area, Action click)
    {
        area.Cursor = Cursors.Hand;
        area.Focusable = true;
        area.MouseLeftButtonUp += (_, _) => click();
        area.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space)) return;
            e.Handled = true;
            click();
        };
    }
    internal readonly Canvas Surface = new() { Margin = new Thickness(38, 12, 38, 0), Height = 615, VerticalAlignment = VerticalAlignment.Top };

    public TaskbarPage()
    {
        // Keep text and input targets in native WPF units, even at fractional display scaling.
        Content = Surface;
        Background = Paint("#F5F7FC");
        Loaded += InitializePage;
    }

    private void InitializePage(object sender, RoutedEventArgs e)
    {
        Loaded -= InitializePage;
        var window = (MainWindow)Window.GetWindow(this);
        double width = 0, middle = 0, panelBottom = Surface.Height;
        Label("任务栏", 0, 0, "TitleText");
        const int sceneTop = 128, barHeight = 47;
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Web", "Wallpaper", "Windows", "img0.jpg");
        Brush wallpaper = File.Exists(file) ? new ImageBrush(new BitmapImage(new Uri(file))) { Stretch = Stretch.UniformToFill } : Paint("#BFD7FF");
        var scene = Box(0, sceneTop, 0, 300, "White", 14);
        scene.Name = "PreviewScene";
        AutomationProperties.SetName(scene, "任务栏预览");
        scene.Background = wallpaper;
        var blur = Box(0, sceneTop, 0, 300, "Transparent", 14);
        blur.Background = wallpaper;
        blur.Effect = new BlurEffect { Radius = 22 };
        var bar = Box(0, sceneTop, 0, barHeight, "White");
        bar.CornerRadius = new(0, 0, 14, 14);
        var left = Box(12, 294, 80, 35, "Transparent", 18);
        var center = Box(0, 291, 224, 41, "Transparent", 17);
        center.Name = "DockPreview";
        var right = Box(0, 294, 181, 35, "Transparent", 18);
        Border[] islands = [left, center, right];
        int firstIcon = Surface.Children.Count;
        var weatherIcon = DrawIcon("\uE753", 23, 301, 21, "#F7A716");
        var weatherText = Label("23°", 52, 304);
        var logo = new Border[4];
        for (int i = 0; i < logo.Length; i++)
            logo[i] = Box(0, 305 + i / 2 * 11, 9, 9, "#0683F5", 0);
        string[] icons = ["\uE721", "\uE8B7", "\uE774", "\uE713"];
        var apps = icons.Select(glyph => DrawIcon(glyph, 0, 305, 21)).ToArray();
        Brush[] dark = [Paint(Ink), Paint("#B86D00"), Paint("#02788E"), Paint("#455770")];
        Brush[] light = [Brushes.White, Paint("#FFDD71"), Paint("#80F2FF"), Brushes.White];
        var logoBlue = Paint("#0683F5");
        TextBlock[] traySymbols = [DrawIcon("\uE70E", 0, 309, 13), DrawIcon("\uE701", 0, 307, 16),
            DrawIcon("\uE767", 0, 307, 16)];
        var shadow = new DropShadowEffect { Color = Colors.Black, Opacity = .6, BlurRadius = 3, ShadowDepth = 1 };
        shadow.Freeze();
        var clock = Label("10:24\n2026/12/30", 0, 299);
        clock.Width = 76;
        clock.FontSize = 12;
        clock.LineHeight = 16;
        clock.TextAlignment = TextAlignment.Right;
        var iconShift = new TranslateTransform();
        foreach (UIElement element in Surface.Children.Cast<UIElement>().Skip(firstIcon))
            element.RenderTransform = iconShift;
        string[] modes = ["初始", "透明", "亚克力", "悬浮 Dock"];
        string[] symbols = ["\uE7F4", "\uE7B3", "\uE81E", "\uE8A1"];
        Border[] cards = new Border[modes.Length];
        int current = 0;
        for (int i = 0; i < modes.Length; i++)
        {
            int index = i;
            var card = cards[i] = Box(0, 56, 0, 52, "White");
            card.Name = $"Mode{(TaskbarStyle)i}";
            AutomationProperties.SetName(card, modes[i]);
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
            };
            content.Children.Add(new TextBlock
            {
                Text = symbols[i], FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 19, FontWeight = FontWeights.Normal,
                Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center
            });
            content.Children.Add(new TextBlock
            {
                Text = modes[i], FontFamily = (FontFamily)FindResource("TextFont"), FontSize = 15,
                VerticalAlignment = VerticalAlignment.Center
            });
            card.Child = content;
            card.MouseEnter += (_, _) => PaintMode(index);
            card.MouseLeave += (_, _) => PaintMode(index);
            card.IsKeyboardFocusedChanged += (_, _) => PaintMode(index);
        }
        void PaintMode(int index)
        {
            var card = cards[index];
            bool active = current == index;
            bool highlight = card.IsMouseOver || card.IsKeyboardFocused;
            card.Background = Paint(active ? "#EAF2FF" : highlight ? "#F9FBFF" : "White");
            card.BorderBrush = Paint(active ? Blue : highlight ? "#8CADEE" : "#DFE5EE");
            card.BorderThickness = new(active ? 2 : 1);
            AutomationProperties.SetItemStatus(card, active ? "已选中" : "");
            System.Windows.Documents.TextElement.SetForeground(card, active ? (Brush)FindResource("ValueBrush") : Paint("#354865"));
            System.Windows.Documents.TextElement.SetFontWeight(card, active ? FontWeights.SemiBold : FontWeights.Normal);
        }
        const int dockPanelHeight = 170, acrylicPanelHeight = 94;
        var panel = Box(0, panelBottom - dockPanelHeight, 0, dockPanelHeight, "White", 12);
        panel.BorderThickness = new(1);
        panel.BorderBrush = Paint("#E0E5EF");
        var divider = Box(0, panelBottom - dockPanelHeight + 20, 1, dockPanelHeight - 40, "#E0E5EF", 0);
        bool snapshot = window.IsSnapshot;
        var taskbar = window.Taskbar;
        var status = Label("", 150, 9, "SecondaryText");
        status.Name = "TaskbarStatus";
        status.TextAlignment = TextAlignment.Right;
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.IsHitTestVisible = true;
        bool saveFailed = false;
        void UpdateStatus(string message)
        {
            status.Text = saveFailed ? "保存失败，请检查设置文件夹权限。" : message;
            status.ToolTip = status.Text;
            status.Visibility = !snapshot && (saveFailed || taskbar.ShowStatus) ? Visibility.Visible : Visibility.Collapsed;
        }
        bool hasWeather = taskbar.HasWeather;
        taskbar.StatusChanged += UpdateStatus;
        UpdateStatus(taskbar.Status);
        var options = window.Settings.Dock;
        var initial = window.InitialTaskbar;
        var save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        bool changing = false;

        (Slider Input, Action<bool> Show) Control(string name, string caption,
            int column, int row, int min, int max, int value, string unit)
        {
            var label = Label(caption, 0, 0);
            var text = Label("", 0, 0, "SliderValue");
            text.TextAlignment = TextAlignment.Right;
            text.Width = 82;
            var input = Place(new Slider
            {
                Name = name, Style = (Style)FindResource("AdjustmentSlider"),
                Minimum = min, Maximum = max, Value = value
            }, 0, 0);
            AutomationProperties.SetName(input, caption);
            void Seek(MouseEventArgs e)
            {
                double progress = Math.Clamp((e.GetPosition(input).X - 10) / (input.ActualWidth - 20), 0, 1);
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
            void Show(bool visible)
            {
                label.Visibility = text.Visibility = input.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (!visible) return;
                bool dock = current == (int)TaskbarStyle.Dock;
                double x = column * middle + 24;
                double y = panelBottom - panel.Height + 16 + row * 76;
                input.Width = (dock ? middle : width) - 48;
                Canvas.SetLeft(label, x);
                Canvas.SetLeft(input, x);
                Canvas.SetTop(label, y);
                Canvas.SetTop(text, y);
                Canvas.SetLeft(text, x + input.Width - text.Width);
                Canvas.SetTop(input, y + 26);
                text.Text = $"{input.Value:0}{unit}";
            }
            return (input, Show);
        }

        var opacity = Control("Transparency", "玻璃透明度", 0, 0, 0, 100, initial.Transparency, "%");
        var height = Control("DockHeight", "Dock 高度", 1, 0, DockOptions.MinHeight, DockOptions.MaxHeight, options.Height, " px");
        var radius = Control("DockRadius", "圆角大小", 0, 1, 0, options.Height / 2, options.Radius, " px");
        var gap = Control("DockGap", "底部间距", 1, 1, 0, DockOptions.MaxGap, options.Gap, " px");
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
            saveFailed = !window.Settings.TrySaveTaskbar(appearance, options);
            if (!saveFailed) lastSaved = (appearance, options);
            UpdateStatus(taskbar.Status);
        }
        save.Tick += (_, _) => SaveAppearance();
        window.Closing += (_, _) => SaveAppearance();
        // Restoring Explorer on exit must not change the style selected in WinArk.
        window.Closed += (_, _) => SaveAppearance();
        void DrawPreview()
        {
            bool dock = current == (int)TaskbarStyle.Dock;
            bool glass = current is (int)TaskbarStyle.Acrylic or (int)TaskbarStyle.Dock;
            double transparency = slider.Value / 100;
            // Keep the centre glyphs legible over the dark folds of the preview wallpaper.
            bool overWallpaper = wallpaper is ImageBrush &&
                (current == (int)TaskbarStyle.Clear || (glass && transparency >= .45));
            foreach (var tile in logo) tile.Background = overWallpaper ? Brushes.White : logoBlue;
            for (int i = 0; i < apps.Length; i++) apps[i].Foreground = (overWallpaper ? light : dark)[i];
            foreach (var symbol in traySymbols)
            {
                symbol.Foreground = overWallpaper ? Brushes.White : dark[0];
                symbol.Effect = overWallpaper ? shadow : null;
            }
            blur.Visibility = glass ? Visibility.Visible : Visibility.Hidden;
            blur.Opacity = 1 - transparency * transparency;
            var tint = new SolidColorBrush(Color.FromArgb(
                (byte)(255 * (1 - transparency) * (1 - transparency) * blur.Opacity), 242, 246, 252));
            bar.Visibility = dock ? Visibility.Hidden : Visibility.Visible;
            bar.Background = current switch { 0 => Paint("#EBEFF7"), 1 => Brushes.Transparent, _ => tint };
            double bottom = sceneTop + scene.Height;
            Canvas.SetTop(bar, bottom - barHeight);
            double midY = dock ? bottom - options.Gap - options.Height / 2d : bottom - barHeight / 2d;
            iconShift.Y = midY - 315.5;
            var clip = new GeometryGroup();
            foreach (var island in islands)
            {
                bool visible = dock && (island != left || hasWeather);
                island.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
                if (!visible) continue;
                island.Height = options.Height;
                island.CornerRadius = new CornerRadius(options.Radius);
                Canvas.SetTop(island, midY - options.Height / 2d);
                island.Background = tint;
                island.BorderBrush ??= Paint("#ADFFFFFF");
                island.BorderThickness = new(transparency == 1 ? 0 : 1);
                var bounds = new Rect(Canvas.GetLeft(island) - Canvas.GetLeft(blur),
                    Canvas.GetTop(island) - Canvas.GetTop(blur), island.Width, island.Height);
                clip.Children.Add(new RectangleGeometry(bounds, island.CornerRadius.TopLeft, island.CornerRadius.TopLeft));
            }
            blur.Clip = dock ? clip : new RectangleGeometry(new Rect(0, scene.Height - barHeight, width, barHeight));
            weatherText.Visibility = weatherIcon.Visibility = !dock || hasWeather ? Visibility.Visible : Visibility.Hidden;
        }
        taskbar.DockWeatherChanged += visible => { hasWeather = visible; DrawPreview(); };
        void Refresh(bool apply = true)
        {
            bool adjustable = current is (int)TaskbarStyle.Acrylic or (int)TaskbarStyle.Dock;
            bool dock = current == (int)TaskbarStyle.Dock;
            // Keep the selector still. The preview takes the space of unused controls.
            panel.Height = dock ? dockPanelHeight : acrylicPanelHeight;
            panel.Visibility = adjustable ? Visibility.Visible : Visibility.Collapsed;
            Canvas.SetTop(panel, panelBottom - panel.Height);
            scene.Height = blur.Height = panelBottom - sceneTop - (adjustable ? panel.Height + 20 : 0);
            opacity.Show(adjustable);
            height.Show(dock);
            radius.Show(dock);
            gap.Show(dock);
            divider.Visibility = dock ? Visibility.Visible : Visibility.Collapsed;
            DrawPreview();
            if (!snapshot && apply) taskbar.Apply((TaskbarStyle)current, (int)slider.Value, options);
        }
        // NavigationView can finish opening its pane after Loaded. Only reflow
        // the preview and its controls here, never reapply the desktop effect.
        void ArrangeContent()
        {
            width = Math.Max(150, Surface.ActualWidth);
            middle = Math.Floor(width / 2);
            scene.Width = blur.Width = bar.Width = panel.Width = width;
            status.Width = width - Canvas.GetLeft(status);
            Canvas.SetLeft(divider, middle);
            Canvas.SetLeft(center, middle - center.Width / 2);
            Canvas.SetLeft(right, width - right.Width - 12);
            for (int i = 0; i < logo.Length; i++) Canvas.SetLeft(logo[i], middle - 93 + i % 2 * 11);
            for (int i = 0; i < apps.Length; i++) Canvas.SetLeft(apps[i], middle - 52 + i * 41);
            Canvas.SetLeft(traySymbols[0], width - 179);
            Canvas.SetLeft(traySymbols[1], width - 151);
            Canvas.SetLeft(traySymbols[2], width - 126);
            Canvas.SetLeft(clock, width - 105);

            const int gap = 12;
            double stride = (width + gap) / cards.Length;
            for (int i = 0; i < cards.Length; i++)
            {
                Canvas.SetLeft(cards[i], Math.Round(i * stride));
                cards[i].Width = Math.Round((i + 1) * stride) - Math.Round(i * stride) - gap;
            }
        }
        Surface.SizeChanged += (_, args) =>
        {
            if (!args.WidthChanged) return;
            ArrangeContent();
            Refresh(apply: false);
        };
        ArrangeContent();
        void Select(int mode, bool apply = true)
        {
            current = mode;
            for (int i = 0; i < modes.Length; i++) PaintMode(i);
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
    }
}
