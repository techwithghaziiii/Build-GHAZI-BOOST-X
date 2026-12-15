using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using GhaziBoostX.Core.Hardware;

namespace GhaziBoostX.Desktop.Services;

public sealed record MetricsSample(
    double? Cpu, double? Gpu, double? Ram, double? AvailableRamMb,
    double? Disk, double? CpuTemp, double? GpuTemp, double? VramUsedMb, double? VramTotalMb);

/// <summary>Reads REAL values only. Anything unavailable is null, never a placeholder number.</summary>
public sealed class MetricsService : IDisposable
{
    private readonly PerformanceCounter? _cpu;
    private readonly PerformanceCounter? _disk;
    private bool _acpiTempFailed;

    public MetricsService()
    {
        _cpu = Try(() => new PerformanceCounter("Processor", "% Processor Time", "_Total"));
        _disk = Try(() => new PerformanceCounter("PhysicalDisk", "% Disk Time", "_Total"));
        _cpu?.NextValue();
        _disk?.NextValue();
    }

    public MetricsSample Sample()
    {
        double? cpu = Clamp(Try(() => _cpu?.NextValue()));
        double? disk = Clamp(Try(() => _disk?.NextValue()));

        double? ram = null, avail = null;
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            ram = mem.dwMemoryLoad;
            avail = mem.ullAvailPhys / 1024.0 / 1024.0;
        }

        var gpu = ReadNvidia();
        return new MetricsSample(cpu, gpu?.UsagePercent, ram, avail, disk, ReadCpuTemp(),
            gpu?.TemperatureCelsius, gpu?.MemoryUsedMb, gpu?.MemoryTotalMb);
    }

    private static double? Clamp(float? v) => v is null ? null : Math.Round(Math.Min(100, Math.Max(0, v.Value)), 1);

    private double? ReadCpuTemp()
    {
        if (_acpiTempFailed) return null;
        try
        {
            using var s = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            double? best = null;
            foreach (var o in s.Get())
            {
                var c = Convert.ToDouble(o["CurrentTemperature"]) / 10.0 - 273.15;
                if (c is > 0 and < 150) best = Math.Max(best ?? c, c);
            }
            if (best is null) _acpiTempFailed = true; // most PCs expose no ACPI zone: stop asking
            return best;
        }
        catch
        {
            _acpiTempFailed = true;
            return null;
        }
    }

    private static GpuReading? ReadNvidia()
    {
        try
        {
            var psi = new ProcessStartInfo("nvidia-smi",
                "--query-gpu=utilization.gpu,temperature.gpu,memory.used,memory.total --format=csv,noheader,nounits")
            { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi);
            if (p is null) return null;
            var text = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(3000)) { try { p.Kill(); } catch { } return null; }
            return NvidiaSmiParser.Parse(text);
        }
        catch { return null; } // nvidia-smi not installed => no NVIDIA GPU telemetry
    }

    private static T? Try<T>(Func<T?> f) { try { return f(); } catch { return default; } }

    public void Dispose() { _cpu?.Dispose(); _disk?.Dispose(); }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
}

public static class HardwareReader
{
    public static HardwareSnapshot Read()
    {
        string cpu = "", gpu = "";
        int cores = 0, threads = 0;
        long ramMb = 0;

        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor");
            foreach (var o in s.Get())
            {
                cpu = (o["Name"]?.ToString() ?? "").Trim();
                cores += Convert.ToInt32(o["NumberOfCores"] ?? 0);
                threads += Convert.ToInt32(o["NumberOfLogicalProcessors"] ?? 0);
            }
        }
        catch (Exception ex) { Infrastructure.Log.Error("CPU WMI query failed", ex); }

        try
        {
            var names = new List<string>();
            using var s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
            foreach (var o in s.Get()) names.Add((o["Name"]?.ToString() ?? "").Trim());
            // Prefer a discrete card over integrated graphics when both exist.
            gpu = names.FirstOrDefault(n => HardwareClassifier.DetectGpu(n) is GpuFamily.NvidiaRtx or GpuFamily.NvidiaGtx or GpuFamily.AmdRadeonRx or GpuFamily.NvidiaOther)
                  ?? names.FirstOrDefault() ?? "";
        }
        catch (Exception ex) { Infrastructure.Log.Error("GPU WMI query failed", ex); }

        try
        {
            using var s = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem");
            foreach (var o in s.Get()) ramMb = Convert.ToInt64(o["TotalPhysicalMemory"] ?? 0L) / 1024 / 1024;
        }
        catch (Exception ex) { Infrastructure.Log.Error("RAM WMI query failed", ex); }

        // WMI AdapterRAM is capped at 4 GB, so VRAM is deliberately not taken from it.
        return new HardwareSnapshot(cpu, cores, threads, gpu, null, ramMb);
    }
}
