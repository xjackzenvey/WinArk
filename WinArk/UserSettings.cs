using System.IO;
using System.Text.Json;

namespace WinArk;

internal sealed record TaskbarOptions(TaskbarStyle Style = TaskbarStyle.Default, int Transparency = 65)
{
    public TaskbarOptions Normalize() => new(
        Enum.IsDefined(Style) ? Style : TaskbarStyle.Default, Math.Clamp(Transparency, 0, 100));
}

internal sealed record DockOptions(int Height = 48, int Radius = 20, int Gap = 14)
{
    public const int MinHeight = 40, MaxHeight = 72, MaxGap = 48;

    public DockOptions Normalize()
    {
        int h = Math.Clamp(Height, MinHeight, MaxHeight);
        return new(h, Math.Clamp(Radius, 0, h / 2), Math.Clamp(Gap, 0, MaxGap));
    }
}

internal sealed record LauncherOptions(bool Enabled, string[] Applications, string[] Folders, int Transparency = 60)
{
    public static LauncherOptions Default { get; } = new(false, [], []);

    public LauncherOptions Normalize()
    {
        static string[] Clean(string[]? paths) => (paths ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p) && Path.IsPathFullyQualified(p))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return new(Enabled, Clean(Applications), Clean(Folders), Math.Clamp(Transparency, 0, 100));
    }
}

internal sealed class UserSettings
{
    private readonly string _file;
    public bool CloseToTray { get; private set; }
    public TaskbarOptions Taskbar { get; private set; } = new();
    public DockOptions Dock { get; private set; } = new();
    public LauncherOptions Launcher { get; private set; } = LauncherOptions.Default;

    public UserSettings(string file)
    {
        _file = file;
        try
        {
            if (File.Exists(file) && JsonSerializer.Deserialize<Preferences>(File.ReadAllText(file)) is { } saved)
            {
                CloseToTray = saved.CloseToTray;
                Dock = saved.Dock?.Normalize() ?? new();
                Launcher = saved.Launcher?.Normalize() ?? LauncherOptions.Default;
                if (saved.Taskbar is { } taskbar)
                {
                    Enum.TryParse<TaskbarStyle>(taskbar.Style, true, out var style);
                    Taskbar = new TaskbarOptions(style, taskbar.Transparency ?? Taskbar.Transparency).Normalize();
                }
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // A corrupt settings file must not prevent a normal exit.
            CloseToTray = false;
        }
    }

    public bool TrySave(bool enabled) => Write(enabled, Taskbar, Dock, Launcher);
    public bool TrySaveTaskbar(TaskbarOptions taskbar, DockOptions dock) =>
        Write(CloseToTray, taskbar.Normalize(), dock.Normalize(), Launcher);
    public bool TrySaveLauncher(LauncherOptions launcher) => Write(CloseToTray, Taskbar, Dock, launcher.Normalize());

    private bool Write(bool enabled, TaskbarOptions taskbar, DockOptions dock, LauncherOptions launcher)
    {
        var temp = _file + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var appearance = new StoredTaskbar(taskbar.Style.ToString(), taskbar.Transparency);
            File.WriteAllText(temp, JsonSerializer.Serialize(new Preferences(enabled, dock, launcher, appearance)));
            File.Move(temp, _file, true);
            CloseToTray = enabled;
            Taskbar = taskbar;
            Dock = dock;
            Launcher = launcher;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Store stable style names so changing the order of the UI cards is harmless.
    private sealed record StoredTaskbar(string? Style, int? Transparency);
    private sealed record Preferences(bool CloseToTray, DockOptions? Dock = null,
        LauncherOptions? Launcher = null, StoredTaskbar? Taskbar = null);
}
