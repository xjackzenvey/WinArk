using Microsoft.Win32;
using System.IO;

namespace WinArk;

// The current user's Windows startup entry is the source of truth. Reading
// settings, launching the program, and exporting previews never register it.
internal sealed class StartupRegistration
{
    public const string Argument = "--startup";
    private const string Name = "WinArk";
    private readonly string _keyPath;
    private readonly string _executable;
    private string Command => $"\"{_executable}\" {Argument}";

    public StartupRegistration() : this(@"Software\Microsoft\Windows\CurrentVersion\Run",
        Path.Combine(AppContext.BaseDirectory, "WinArk.exe")) { }

    internal StartupRegistration(string keyPath, string executable)
    {
        _keyPath = keyPath;
        _executable = executable;
    }

    private string? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        var value = key?.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value == null) return null;
        if (value is string command && command.StartsWith('\"') &&
            command.EndsWith($"\\WinArk.exe\" {Argument}", StringComparison.OrdinalIgnoreCase))
            return command;
        throw new InvalidOperationException("Windows 中已有其他同名启动项，未修改该项。");
    }

    public bool Enabled => string.Equals(Read(), Command, StringComparison.OrdinalIgnoreCase);

    public void SetEnabled(bool enabled)
    {
        if (enabled == Enabled) return;
        if (enabled)
        {
            if (!File.Exists(_executable)) throw new IOException("找不到 WinArk.exe。");
            if (Command.Length > 260) throw new InvalidOperationException("启动命令过长，请将 WinArk 移至较短的路径。");
            using var key = Registry.CurrentUser.CreateSubKey(_keyPath);
            key.SetValue(Name, Command, RegistryValueKind.String);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(_keyPath, writable: true);
            key?.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
