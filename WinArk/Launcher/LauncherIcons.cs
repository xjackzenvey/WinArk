using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinArk;

internal static class LauncherIcons
{
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim Slots = new(3);

    public static async Task<ImageSource?> Get(string path)
    {
        if (Cache.TryGetValue(path, out var icon)) return icon;
        await Slots.WaitAsync();
        try
        {
            if (Cache.TryGetValue(path, out icon)) return icon;
            icon = await Task.Run(() => Read(path));
            if (Cache.Count >= 256) Cache.Clear();
            Cache[path] = icon;
            return icon;
        }
        finally { Slots.Release(); }
    }

    private static BitmapSource? Read(string path)
    {
        nint bitmap = 0;
        IShellItemImageFactory? factory = null;
        try
        {
            Guid id = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(path, 0, ref id, out factory) < 0 || factory == null) return null;
            if (factory.GetImage(new(48, 48), 4 /* SIIGBF_ICONONLY */, out bitmap) < 0 || bitmap == 0) return null;
            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception) { return null; } // Fall back to the glyph for this item type.
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            if (factory != null) Marshal.ReleaseComObject(factory);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Size(int width, int height)
    {
        public readonly int Width = width, Height = height;
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(Size size, uint flags, out nint bitmap);
    }

    [DllImport("shell32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHCreateItemFromParsingName(string path, nint context, ref Guid id, out IShellItemImageFactory? factory);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint handle);
}
