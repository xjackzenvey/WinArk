using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace WinArk;

public partial class LauncherPage : UserControl
{
    private LauncherController? _launcher;
    private bool _sync;
    private string? _inputError;
    private sealed record Source(string Name, string Path, bool Folder, bool Missing)
    {
        public string Label => Missing ? "路径不可用" : System.IO.Path.GetDirectoryName(Path) ?? "";
        public string Glyph => Folder ? "\uE8B7" : "\uECAA";
    }

    public LauncherPage()
    {
        InitializeComponent();
        var image = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "Web", "Wallpaper", "Windows", "img0.jpg");
        if (File.Exists(image))
            Wallpaper.Background = new ImageBrush(new BitmapImage(new Uri(image))) { Stretch = Stretch.UniformToFill };
        Loaded += (_, _) =>
        {
            _launcher = ((MainWindow)Window.GetWindow(this)).Launcher;
            _launcher.SaveFailed += Render;
            GlassSlider.Value = _launcher.Transparency;
            UpdatePreview(_launcher.Transparency);
            _launcher.Index.Changed += Render;
            _launcher.Index.Start();
            Render();
        };
        Unloaded += (_, _) =>
        {
            if (_launcher != null) _launcher.Index.Changed -= Render;
            if (_launcher != null) _launcher.SaveFailed -= Render;
            if (_launcher is { Registered: false }) _launcher.Index.Stop();
            _launcher = null;
        };
        IsVisibleChanged += (_, _) =>
        {
            if (_launcher == null) return;
            if (IsVisible) _launcher.Index.Start();
            else if (!_launcher.Registered) _launcher.Index.Stop();
        };
    }

    private void ChangeTransparency(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_launcher == null) return;
        int value = (int)Math.Round(e.NewValue);
        UpdatePreview(value);
        _launcher.SetTransparency(value);
    }

    private void UpdatePreview(int value)
    {
        TransparencyValue.Text = $"{value}%";
        GlassPreview.Background = LauncherGlass.Tint(value);
    }

    private void Render()
    {
        if (_launcher == null) return;
        var index = _launcher.Index;
        var catalog = index.Catalog;
        var options = _launcher.Options;
        _sync = true;
        Shortcut.IsChecked = Window.GetWindow(this) is MainWindow { IsSnapshot: true } ? options.Enabled : _launcher.Registered;
        _sync = false;
        string? error = _inputError ?? _launcher.Error ?? index.Error ??
            (catalog.ShellUnavailable ? "无法读取完整的系统应用列表，已使用开始菜单目录中的快捷方式。" : null);
        Error.Text = error ?? "";
        Error.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
        Total.Text = $"已索引 {catalog.Items.Length:N0} 项";
        StartCount.Text = index.Busy ? "正在更新…" : $"{catalog.StartCount} 个应用";
        RefreshButton.IsEnabled = !index.Busy;
        Source Row(string path, bool folder) => new(LauncherItem.Local(path, folder).Name, path, folder,
            catalog.Missing.Contains(path, StringComparer.OrdinalIgnoreCase));
        var rows = options.Applications.Select(p => Row(p, false)).Concat(options.Folders.Select(p => Row(p, true))).ToArray();
        Sources.ItemsSource = rows;
        Total.Visibility = rows.Length > 0 && !index.Busy ? Visibility.Visible : Visibility.Collapsed;
        EmptyState.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SourcesScroll.Visibility = rows.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ToggleShortcut(object sender, RoutedEventArgs e)
    {
        if (_sync || _launcher == null) return;
        _inputError = null;
        _launcher.SetEnabled(Shortcut.IsChecked == true);
        Render();
    }

    private void Refresh(object sender, RoutedEventArgs e)
    {
        _inputError = null;
        _launcher?.Index.Refresh();
    }

    private void OpenSearch(object sender, RoutedEventArgs e) => _launcher?.OpenSearch(GlassSlider);

    private void AddApps(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择应用或快捷方式",
            Multiselect = true,
            DereferenceLinks = false,
            Filter = "应用和快捷方式|*.exe;*.lnk;*.appref-ms;*.url;*.msc;*.com"
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) AddSources(dialog.FileNames);
    }

    private void AddFolders(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择要索引的文件夹", Multiselect = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) AddSources(dialog.FolderNames);
    }

    private void DragSources(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void AddDropped(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddSources(files);
    }

    internal void AddSources(IEnumerable<string> paths)
    {
        if (_launcher == null) return;
        var apps = _launcher.Options.Applications.ToList();
        var folders = _launcher.Options.Folders.ToList();
        _inputError = null;
        foreach (string path in paths)
        {
            if (Directory.Exists(path)) folders.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)));
            else if (File.Exists(path) && LauncherItem.IsApplication(path)) apps.Add(Path.GetFullPath(path));
            else _inputError = "已跳过不支持的项目。要搜索普通文件，请添加它所在的文件夹。";
        }
        _launcher.UpdateSources(apps.ToArray(), folders.ToArray());
        Render();
    }

    private void RemoveSource(object sender, RoutedEventArgs e)
    {
        if (_launcher == null || sender is not FrameworkElement { DataContext: Source row }) return;
        _inputError = null;
        var options = _launcher.Options;
        _launcher.UpdateSources(options.Applications.Where(p => p != row.Path).ToArray(),
            options.Folders.Where(p => p != row.Path).ToArray());
        Render();
    }
}
