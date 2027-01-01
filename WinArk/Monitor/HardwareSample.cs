using Microsoft.Win32;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace WinArk;

internal sealed record GraphicsSample(long Id, string Name, double? Temperature, long[] RunningTimes);
internal sealed record HardwareSample(long Time, long Idle, long Total, List<GraphicsSample> Graphics, bool GraphicsAvailable)
{
    internal static string ProcessorName { get; } = GetProcessorName();

    private static string GetProcessorName()
    {
        try
        {
            if (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                "ProcessorNameString", null) is string name)
                return Regex.Replace(name.Trim(), @"\s+\d+-Core Processor$|\(R\)|\(TM\)", "");
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { }
        return "处理器";
    }

    internal static HardwareSample Capture()
    {
        var cards = new List<GraphicsSample>();
        bool available;
        try
        {
            available = ReadGraphics((id, name, temp, _, times) => cards.Add(new(id,
                string.IsNullOrWhiteSpace(name) ? "独立显卡" : name,
                temp is > 0 and <= 1500 ? temp / 10.0 : null, times))) >= 0;
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            available = false;
        }
        var time = Stopwatch.GetTimestamp();
        if (!GetSystemTimes(out long idle, out long kernel, out long user))
            return new(time, 0, 0, cards, available);
        // On Windows the kernel time already includes idle time.
        return new(time, idle, kernel + user, cards, available);
    }

    // Wait for a useful counter delta without occupying either the UI thread
    // or a worker. A slow driver must not delay the appearance of the popup.
    internal static async Task<HardwareSample> CaptureNextAsync(Task<HardwareSample> baseline, CancellationToken token)
    {
        await baseline.ConfigureAwait(false);
        await Task.Delay(60, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return Capture();
    }

    internal double? CpuUsageSince(HardwareSample before)
    {
        long elapsed = Total - before.Total, idle = Idle - before.Idle;
        if (before.Total == 0 || elapsed <= 0 || idle < 0 || idle > elapsed) return null;
        return 100d * (elapsed - idle) / elapsed;
    }

    internal double? GpuUsageSince(HardwareSample before, GraphicsSample gpu)
    {
        var previous = before.Graphics.Find(g => g.Id == gpu.Id);
        if (previous == null || previous.RunningTimes.Length != gpu.RunningTimes.Length) return null;
        // WDDM node running times and TimeSpan ticks both use 100 ns units.
        // Engines can be busy concurrently. Report the busiest, not their sum.
        long ticks = Stopwatch.GetElapsedTime(before.Time, Time).Ticks;
        if (ticks <= 0) return null;
        long busiest = -1;
        for (int i = 0; i < gpu.RunningTimes.Length; i++)
        {
            long old = previous.RunningTimes[i], current = gpu.RunningTimes[i];
            if (old >= 0 && current >= old) busiest = Math.Max(busiest, current - old);
        }
        return busiest < 0 ? null : Math.Min(100, 100d * busiest / ticks);
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    private delegate void Report(long luid, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, uint tenths,
        uint count, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 3)] long[] times);

    [DllImport("WinArk.Monitor.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern int ReadGraphics(Report report);
}

internal static class CpuThermalZone
{
    // A generic TZ00/TZ01, chassis, or GPU zone must never be presented as CPU temperature.
    internal static double? Celsius(string? name, double tenthsKelvin)
    {
        if (name == null || !Regex.IsMatch(name, @"(?:^|[^a-z])(?:T?CPU|PROC(?:ESSOR)?)(?:Z|TEMP|TZ)?(?:[^a-z]|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
        double value = tenthsKelvin / 10 - 273.15;
        return value is > 0 and <= 150 ? value : null;
    }

    internal static double? Read()
    {
        return Query(@"root\WMI", "SELECT InstanceName,CurrentTemperature FROM MSAcpi_ThermalZoneTemperature", true)
            ?? Query(@"root\CIMV2", "SELECT Name,HighPrecisionTemperature,Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation", false);
    }

    private static double? Query(string scope, string query, bool acpi)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, query);
            searcher.Options.Timeout = TimeSpan.FromSeconds(2);
            using var zones = searcher.Get();
            double? hottest = null;
            foreach (ManagementBaseObject zone in zones)
            {
                using (zone)
                {
                    var name = zone[acpi ? "InstanceName" : "Name"] as string;
                    var temperature = Convert.ToDouble(zone[acpi ? "CurrentTemperature" : "HighPrecisionTemperature"]);
                    if (!acpi && temperature <= 0) temperature = Convert.ToDouble(zone["Temperature"]) * 10;
                    if (Celsius(name, temperature) is double c) hottest = Math.Max(hottest ?? c, c);
                }
            }
            return hottest;
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException
            or System.Security.SecurityException or InvalidOperationException or TimeoutException) { return null; }
    }
}
