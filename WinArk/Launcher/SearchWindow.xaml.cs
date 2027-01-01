using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace WinArk;

internal partial class SearchWindow : Window
{
    private readonly LauncherIndex _index;
    private readonly LauncherGlass _glass = new();
    private bool _useGlass;
    private int _transparency;
    private FrameworkElement? _adjuster;
    private Window? _settingsWindow;
    private CancellationTokenSource? _query;
    private bool _closing;
    internal Task Pending { get; private set; } = Task.CompletedTask;

    internal SearchWindow(LauncherIndex index, int transparency)
    {
        _index = index;
        _transparency = transparency;
        InitializeComponent();
        Panel.SizeChanged += (_, _) => SyncSurface();
        LocationChanged += (_, _) => SyncSurface();
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(SyncSurface, DispatcherPriority.Loaded);
        _index.Changed += Refresh;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) return;
            StopAdjusting();
            _glass.Hide();
            _query?.Cancel();
            Query.Clear();
            Results.ItemsSource = null;
            ResultsPanel.Visibility = Visibility.Collapsed;
        };
    }

    public void SetTransparency(int value)
    {
        _transparency = value;
        Panel.Background = LauncherGlass.Tint(_useGlass ? value : 0);
    }

    private void SyncSurface()
    {
        if (!IsVisible || _closing || Panel.ActualWidth <= 0 || Panel.ActualHeight <= 0) return;
        var area = new Rect(Panel.TranslatePoint(new Point(), this), Panel.RenderSize);
        double radius = Panel.CornerRadius.TopLeft;
        // Remove the centre of the WPF shadow, leaving a transparent opening
        // for the compositor to show through from immediately below the HWND.
        var outside = new RectangleGeometry(new Rect(ShadowHost.RenderSize));
        var inside = new RectangleGeometry(new Rect(Panel.TranslatePoint(new Point(), ShadowHost), Panel.RenderSize),
            radius, radius);
        ShadowHost.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, outside, inside);
        if (_useGlass && !_glass.Place(area, radius, VisualTreeHelper.GetDpi(this)))
        {
            _glass.Hide();
            _useGlass = false;
            SetTransparency(_transparency);
        }
    }

    public void Present(FrameworkElement? adjuster = null)
    {
        var area = Forms.Screen.FromHandle(GetForegroundWindow()).WorkingArea;
        var handle = new WindowInteropHelper(this).EnsureHandle();
        _useGlass = _glass.Prepare(handle);
        SetTransparency(_transparency);
        var scale = VisualTreeHelper.GetDpi(this);
        double width = area.Width / scale.DpiScaleX, height = area.Height / scale.DpiScaleY;
        Width = Math.Min(688, width);
        double offset = Math.Min(height * .25, Math.Max(0, height - 560));
        // Opening from the launcher page leaves its slider accessible, even
        // after the results expand. Global hotkey placement is unchanged.
        StopAdjusting();
        if (adjuster is { IsVisible: true })
        {
            _adjuster = adjuster;
            _settingsWindow = Window.GetWindow(adjuster);
            _settingsWindow.PreviewMouseDown += SettingsMouseDown;
            _settingsWindow.PreviewKeyDown += SettingsKeyDown;
            _settingsWindow.Deactivated += Dismiss;
            _settingsWindow.LocationChanged += SettingsMoved;
            _settingsWindow.IsVisibleChanged += SettingsHidden;
            double below = (adjuster.PointToScreen(new Point(0, adjuster.ActualHeight)).Y - area.Top) / scale.DpiScaleY;
            offset = Math.Clamp(below + 2, 0, Math.Max(0, height - 246));
        }
        Results.MaxHeight = Math.Clamp(height - offset - 190, 56, 336);
        Left = area.Left / scale.DpiScaleX + (width - Width) / 2;
        Top = area.Top / scale.DpiScaleY + offset;
        Show();
        SetForegroundWindow(handle);
        Activate();
        SyncSurface();
        Keyboard.Focus(Query);
        Dispatcher.InvokeAsync(() => { if (IsActive) Query.Focus(); }, DispatcherPriority.Input);
    }

    private void Dismiss(object? sender, EventArgs e)
    {
        if (_closing || !IsVisible) return;
        if (_settingsWindow == null) { Hide(); return; }
        // Let WPF finish transferring activation between the two WinArk windows.
        Dispatcher.InvokeAsync(() =>
        {
            if (_closing || !IsVisible || IsActive) return;
            if (_settingsWindow?.IsActive == true && _adjuster is { IsVisible: true } slider &&
                (slider.IsMouseCaptureWithin || new Rect(slider.RenderSize).Contains(Mouse.GetPosition(slider)))) return;
            Hide();
        }, DispatcherPriority.Input);
    }

    private void SettingsMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_adjuster?.IsMouseOver != true) Hide();
    }

    private void SettingsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Hide(); e.Handled = true; }
    }

    private void SettingsMoved(object? sender, EventArgs e) => Hide();
    private void SettingsHidden(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false) Hide();
    }

    private void StopAdjusting()
    {
        if (_settingsWindow == null) return;
        _settingsWindow.PreviewMouseDown -= SettingsMouseDown;
        _settingsWindow.PreviewKeyDown -= SettingsKeyDown;
        _settingsWindow.Deactivated -= Dismiss;
        _settingsWindow.LocationChanged -= SettingsMoved;
        _settingsWindow.IsVisibleChanged -= SettingsHidden;
        _settingsWindow = null;
        _adjuster = null;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_closing) return;
        e.Cancel = true;
        Hide();
    }

    public void Shutdown()
    {
        _closing = true;
        StopAdjusting();
        _glass.Dispose();
        _index.Changed -= Refresh;
        _query?.Cancel();
        _query?.Dispose();
        _query = null;
        Close();
    }

    private void QueryChanged(object sender, TextChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        Placeholder.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _query?.Cancel();
        _query?.Dispose();
        _query = null;
        string text = Query.Text.Trim();
        if (text.Length == 0 || !IsVisible)
        {
            ResultsPanel.Visibility = Visibility.Collapsed;
            Results.ItemsSource = null;
            return;
        }
        _query = new();
        Pending = FindMatches(text, _query.Token);
    }

    private async Task FindMatches(string text, CancellationToken token)
    {
        var catalog = _index.Catalog;
        LauncherItem[] matches;
        try
        {
            if (catalog.Items.Length > 3000)
            {
                await Task.Delay(35, token);
                matches = await Task.Run(() => catalog.Search(text, token), token);
            }
            else matches = catalog.Search(text, token);
        }
        catch (OperationCanceledException) { return; }
        if (token.IsCancellationRequested || !IsVisible) return;
        ResultsPanel.Visibility = Visibility.Visible;
        Results.ItemsSource = matches;
        Message.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Results.Visibility = matches.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Message.Text = _index.Error ?? (_index.Busy ? "正在更新索引…" : "未找到结果");
        LimitNote.Visibility = matches.Length == LauncherCatalog.Limit ? Visibility.Visible : Visibility.Collapsed;
        LimitNote.Text = $"显示前 {LauncherCatalog.Limit} 项";
        if (matches.Length > 0) Select(0);
    }

    private void Select(int index)
    {
        Results.SelectedIndex = Math.Clamp(index, 0, Results.Items.Count - 1);
        Results.ScrollIntoView(Results.SelectedItem);
    }

    private async void HandleKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; Hide(); return; }
        if (e.Key is not (Key.Up or Key.Down or Key.Enter) || e.IsRepeat && e.Key == Key.Enter) return;
        e.Handled = true;
        var pending = Pending;
        await pending;
        if (!IsVisible || pending != Pending || Results.Items.Count == 0) return;
        if (e.Key == Key.Enter && Results.SelectedItem is LauncherItem item) Open(item);
        else Select(Results.SelectedIndex + (e.Key == Key.Down ? 1 : -1));
    }

    private void ActivateItem(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (Pending.IsCompleted && sender is ListBoxItem { DataContext: LauncherItem item }) Open(item);
    }

    private void Open(LauncherItem item)
    {
        try
        {
            LauncherController.Launch(item);
            Hide();
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Message.Text = $"无法打开“{item.Name}”。{e.Message}";
            Message.Visibility = Visibility.Visible;
            Query.Focus();
        }
    }

    private void LoadIcon(object sender, RoutedEventArgs e)
    {
        var image = (Image)sender;
        image.DataContextChanged -= IconChanged;
        image.DataContextChanged += IconChanged;
        UpdateIcon(image);
    }

    private static void IconChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdateIcon((Image)sender);
    private static async void UpdateIcon(Image image)
    {
        image.Source = null;
        if (image.DataContext is not LauncherItem item) return;
        var icon = await LauncherIcons.Get(item.Target);
        if (ReferenceEquals(image.DataContext, item)) image.Source = icon;
    }

    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint hwnd);
}
