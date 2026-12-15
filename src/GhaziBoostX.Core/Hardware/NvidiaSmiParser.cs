using System.Globalization;

namespace GhaziBoostX.Core.Hardware;

public sealed record GpuReading(double? UsagePercent, double? TemperatureCelsius, double? MemoryUsedMb, double? MemoryTotalMb);

/// <summary>
/// Parses the output of:
/// nvidia-smi --query-gpu=utilization.gpu,temperature.gpu,memory.used,memory.total --format=csv,noheader,nounits
/// Non-numeric fields ("[N/A]", "[Not Supported]") become null.
/// </summary>
public static class NvidiaSmiParser
{
    public static GpuReading? Parse(string? output)
    {
        if (string.IsNullOrWhiteSpace(output)) return null;
        var line = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        if (line is null) return null;

        var parts = line.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length < 4) return null;

        var r = new GpuReading(Num(parts[0]), Num(parts[1]), Num(parts[2]), Num(parts[3]));
        return r.UsagePercent is null && r.TemperatureCelsius is null && r.MemoryUsedMb is null ? null : r;
    }

    private static double? Num(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}
