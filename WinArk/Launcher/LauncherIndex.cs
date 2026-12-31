using System.IO;
using System.Windows.Threading;

namespace WinArk;

// The UI only sees immutable snapshots. Folder names stay in memory, not in settings.
internal sealed class LauncherIndex(UserSettings settings) : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private List<FileSystemWatcher> _watchers = [];
    private CancellationTokenSource? _scan;
    private bool _disposed, _again;
    public bool Busy { get; private set; }
    public string? Error { get; private set; }
    public LauncherCatalog Catalog { get; private set; } = LauncherCatalog.Empty;
    public Task Ready { get; private set; } = Task.CompletedTask;
    public event Action? Changed;

    public void Start()
    {
        if (_scan == null) Refresh();
    }

    public void Refresh()
    {
        if (_disposed) return;
        _debounce.Stop();
        _again = false;
        _scan?.Cancel();
        _scan?.Dispose();
        _scan = new();
        _debounce.Tick -= OnTick;
        _debounce.Tick += OnTick;
        Ready = Rebuild(_scan.Token);
    }

    private async Task Rebuild(CancellationToken token)
    {
        var options = settings.Launcher;
        bool cold = Catalog.Items.Length == 0;
        Busy = true;
        Error = null;
        Changed?.Invoke();
        try
        {
            // Opening a disconnected network share must not block the UI.
            var watchers = await Task.Run(() => CreateWatchers(options, token), token);
            if (token.IsCancellationRequested)
            {
                foreach (var watcher in watchers) watcher.Dispose();
                return;
            }
            foreach (var watcher in _watchers) watcher.Dispose();
            _watchers = watchers;
            void AppsReady(LauncherCatalog apps)
            {
                if (!cold) return;
                _dispatcher.InvokeAsync(() =>
                {
                    if (!token.IsCancellationRequested && Busy)
                    {
                        Catalog = apps;
                        Changed?.Invoke();
                    }
                });
            }
            var updated = await Task.Run(() => LauncherCatalog.Build(options, token, AppsReady), token);
            if (!token.IsCancellationRequested) Catalog = updated;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) Error = $"索引失败，点击刷新重试。{ex.Message}";
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                Busy = false;
                Changed?.Invoke();
                if (_again) Schedule();
            }
        }
    }

    private List<FileSystemWatcher> CreateWatchers(LauncherOptions options, CancellationToken token)
    {
        var watchers = new List<FileSystemWatcher>();
        foreach (var dir in LauncherCatalog.StartRoots.Concat(options.Folders).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (token.IsCancellationRequested) break;
            try
            {
                var watcher = new FileSystemWatcher(dir)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName
                };
                watchers.Add(watcher);
                watcher.Created += Invalidate;
                watcher.Deleted += Invalidate;
                watcher.Renamed += Invalidate;
                watcher.Error += Invalidate;
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
            {
                // Disconnected drives can still be re-indexed with Refresh.
            }
        }
        return watchers;
    }

    private int _queued;
    private void Invalidate(object sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _queued, 1) == 0)
            _dispatcher.InvokeAsync(() =>
            {
                Interlocked.Exchange(ref _queued, 0);
                Schedule();
            });
    }

    private void Schedule()
    {
        if (_disposed || _scan == null) return;
        _debounce.Stop();
        _debounce.Start();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _debounce.Stop();
        if (Busy) _again = true;
        else Refresh();
    }

    public void Stop()
    {
        _debounce.Stop();
        _scan?.Cancel();
        _scan?.Dispose();
        _scan = null;
        foreach (var watcher in _watchers) watcher.Dispose();
        _watchers.Clear();
        Catalog = LauncherCatalog.Empty;
        Busy = false;
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
    }
}
