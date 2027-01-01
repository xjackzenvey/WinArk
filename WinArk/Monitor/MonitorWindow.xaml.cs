using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace WinArk;

internal sealed class DeviceReading(string kind, string model, long? adapterId) : ObservableObject
{
    public string Kind => kind;
    public string Model => model;
    public long? AdapterId => adapterId;
    private bool IsCpu => AdapterId == null;
    public string Accent => IsCpu ? "#3274F1" : "#0C9B94";
    public string Badge => IsCpu ? "#E6F0FF" : "#DDF5F2";
    public string Symbol => IsCpu
        ? "M2,2 H14 V14 H2 Z M5,5 H11 V11 H5 Z M5,0 V2 M11,0 V2 M5,14 V16 M11,14 V16 M0,5 H2 M0,11 H2 M14,5 H16 M14,11 H16"
        : "M0,2 H17 V13 H0 Z M3,13 V15 H11 V13 M10,7.5 A3,3 0 1 0 4,7.5 A3,3 0 1 0 10,7.5 M13,6 V9";
    public string TemperatureTip => Temperature.HasValue
        ? (IsCpu ? "Windows 报告的处理器热区温度" : "显卡驱动报告的温度")
        : (IsCpu ? "Windows 未提供可识别的 CPU 热区读数" : "显卡驱动未提供温度读数");

    public double? Usage { get; private set; }
    public double? Temperature { get; private set; }
    public string UsageUnit => Usage.HasValue ? "%" : "";
    public string UsageText => Usage is double u ? $"{u:0}%" : "—";
    public double Fraction => (Usage ?? 0) / 100;
    public string TemperatureText => Temperature is double c ? $"{c:0} °C" : "";
    public Visibility WithTemperature => Temperature.HasValue ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WithoutTemperature => Temperature.HasValue ? Visibility.Collapsed : Visibility.Visible;

    public void Update(double? usage, double? temperature)
    {
        if (Usage != usage)
        {
            bool unitChanged = Usage.HasValue != usage.HasValue;
            Usage = usage;
            OnPropertyChanged(nameof(Usage));
            if (unitChanged) OnPropertyChanged(nameof(UsageUnit));
            OnPropertyChanged(nameof(UsageText));
            OnPropertyChanged(nameof(Fraction));
        }
        if (Temperature == temperature) return;
        bool availabilityChanged = Temperature.HasValue != temperature.HasValue;
        Temperature = temperature;
        OnPropertyChanged(nameof(Temperature));
        OnPropertyChanged(nameof(TemperatureText));
        if (availabilityChanged)
        {
            OnPropertyChanged(nameof(WithTemperature));
            OnPropertyChanged(nameof(WithoutTemperature));
            OnPropertyChanged(nameof(TemperatureTip));
        }
    }
}

internal partial class MonitorWindow : Window
{
    private readonly ObservableCollection<DeviceReading> _devices = [];
    private readonly DeviceReading _cpu = new("CPU", HardwareSample.ProcessorName, null);
    private System.Drawing.Rectangle _workArea;
    private CancellationTokenSource? _session;
    private Task _temperaturePoll = Task.CompletedTask;
    private long _nextThermalPoll;
    private long _dismissedAt = -1000;
    internal bool RecentlyDismissed => Environment.TickCount64 - _dismissedAt < 300;
    internal bool Monitoring => _session != null;
    internal int SampleCount { get; private set; }

    internal MonitorWindow()
    {
        InitializeComponent();
        _devices.Add(_cpu);
        Devices.ItemsSource = _devices;
        SizeChanged += (_, _) => Place();
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(Place);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) return;
            _session?.Cancel();
            _session = null;
        };
    }

    internal async Task PresentAsync(System.Drawing.Point anchor, Task<HardwareSample> baseline, Task<HardwareSample> next)
    {
        if (IsVisible) return;
        _workArea = Forms.Screen.FromPoint(anchor).WorkingArea;
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        var dpi = VisualTreeHelper.GetDpi(this);
        Viewport.MaxHeight = Math.Max(100, _workArea.Height / dpi.DpiScaleY - 120);
        Left = _workArea.Right / dpi.DpiScaleX - Width;
        Top = _workArea.Bottom / dpi.DpiScaleY - 350;
        SampleCount = 0;
        // Reuse the window and its rows. Show placeholders rather than old
        // measurements if the first graphics query hasn't finished yet.
        bool ready = baseline.IsCompletedSuccessfully && next.IsCompletedSuccessfully;
        if (ready) RefreshDevices(await baseline, await next);
        else if (baseline.IsCompletedSuccessfully) RefreshDevices(null, await baseline);
        else
        {
            GpuError.Visibility = Visibility.Collapsed;
            foreach (var device in _devices) device.Update(null, null);
        }
        using var session = new CancellationTokenSource();
        _session = session;
        try
        {
            Show();
            Place();
            SetForegroundWindow(hwnd);
            Activate();
            var current = await next.WaitAsync(session.Token);
            if (session.IsCancellationRequested) return;
            if (!ready) RefreshDevices(await baseline, current);
            PollTemperature(session.Token);
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            while (await timer.WaitForNextTickAsync(session.Token))
            {
                var before = current;
                current = await Task.Run(HardwareSample.Capture, session.Token);
                if (session.IsCancellationRequested) break;
                RefreshDevices(before, current);
                PollTemperature(session.Token);
            }
        }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { }
        finally
        {
            if (_session == session) _session = null;
        }
    }

    private void PollTemperature(CancellationToken token)
    {
        // WMI can lag behind the other sensors. Only one request may be in
        // flight, including across a hide/reopen, and no retries while hidden.
        if (_temperaturePoll.IsCompleted && Environment.TickCount64 >= _nextThermalPoll)
            _temperaturePoll = ReadTemperatureAsync(token);
    }

    private async Task ReadTemperatureAsync(CancellationToken token)
    {
        var temperature = await Task.Run(CpuThermalZone.Read);
        if (temperature == null) _nextThermalPoll = Environment.TickCount64 + 30000;
        if (!token.IsCancellationRequested) _cpu.Update(_cpu.Usage, temperature);
    }

    private void RefreshDevices(HardwareSample? before, HardwareSample now)
    {
        _cpu.Update(before == null ? null : now.CpuUsageSince(before), SampleCount == 0 ? null : _cpu.Temperature);
        GpuError.Visibility = now.GraphicsAvailable ? Visibility.Collapsed : Visibility.Visible;
        for (int i = _devices.Count - 1; i > 0; --i)
            if (!now.Graphics.Exists(g => g.Id == _devices[i].AdapterId && g.Name == _devices[i].Model))
                _devices.RemoveAt(i);
        foreach (var gpu in now.Graphics)
        {
            var row = _devices.FirstOrDefault(d => d.AdapterId == gpu.Id);
            if (row == null)
            {
                row = new DeviceReading("GPU", gpu.Name, gpu.Id);
                _devices.Add(row);
            }
            row.Update(before == null ? null : now.GpuUsageSince(before, gpu), gpu.Temperature);
        }
        if (before != null) SampleCount++;
    }

    private void Place()
    {
        if (!IsVisible) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (!GetWindowRect(hwnd, out var r)) return;
        int x = Math.Max(_workArea.Left, _workArea.Right - (r.Right - r.Left));
        int y = Math.Max(_workArea.Top, _workArea.Bottom - (r.Bottom - r.Top));
        SetWindowPos(hwnd, 0, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
    }

    private void HandleKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; Hide(); }
    }

    private void CloseCard(object sender, RoutedEventArgs e) => Hide();

    private void Dismiss(object? sender, EventArgs e)
    {
        if (!IsVisible || _session == null) return;
        _dismissedAt = Environment.TickCount64;
        Hide();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_session != null)
        {
            // Alt+F4 dismisses the card, leaving the tray controller alive.
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Bounds rect);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, int flags);
}
