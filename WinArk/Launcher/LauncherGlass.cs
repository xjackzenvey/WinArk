using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace WinArk;

// Only the colour wash changes while dragging. Shell blur, foreground, text,
// highlight, and shadow all have independent opacity.
internal sealed class LauncherGlass : IDisposable
{
    private const string Library = "WinArk.LauncherGlass.dll";
    private nint _instance;
    private bool _supported = true;

    public static Brush Tint(int transparency)
    {
        double t = Math.Clamp(transparency, 0, 100) / 100d;
        // Keep a soft luminous base at the clearest setting for dark desktops.
        var brush = new LinearGradientBrush(
            Color.FromArgb((byte)Math.Round(255 * (1 - .60 * t)), 255, 255, 255),
            Color.FromArgb((byte)Math.Round(255 * (1 - .68 * t)), 243, 247, 255),
            new Point(0, 0), new Point(.24, 1));
        brush.Freeze();
        return brush;
    }

    public bool Prepare(nint window)
    {
        if (!_supported || SystemParameters.HighContrast) return false;
        try
        {
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "EnableTransparency", 1) is 0) return false;
            if (_instance == 0 && AttachGlass(window, out _instance) < 0) return false;
            return _instance != 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            _supported = false;
            return false;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    public bool Place(Rect area, double radius, DpiScale dpi)
    {
        if (_instance == 0 || area.IsEmpty) return false;
        int X(double v) => (int)Math.Round(v * dpi.DpiScaleX);
        int Y(double v) => (int)Math.Round(v * dpi.DpiScaleY);
        return PlaceGlass(_instance, X(area.Left), Y(area.Top),
            X(area.Right) - X(area.Left), Y(area.Bottom) - Y(area.Top), X(radius)) >= 0;
    }

    public void Hide()
    {
        if (_instance != 0) PlaceGlass(_instance, 0, 0, 0, 0, 0);
    }

    public void Dispose()
    {
        if (_instance != 0) DetachGlass(_instance);
        _instance = 0;
    }

    [DllImport(Library, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern int AttachGlass(nint window, out nint instance);
    [DllImport(Library, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern int PlaceGlass(nint instance, float x, float y, float width, float height, float radius);
    [DllImport(Library, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern void DetachGlass(nint instance);
}
