using System.Text.RegularExpressions;

namespace GhaziBoostX.Core.Hardware;

public enum HardwareTier { Unknown, Low, Mid, High }

public enum CpuFamily { Unknown, IntelCeleronPentium, IntelCoreI3, IntelCoreI5, IntelCoreI7, IntelCoreI9, AmdRyzen3, AmdRyzen5, AmdRyzen7, AmdRyzen9, AmdOther }

public enum GpuFamily { Unknown, IntelIntegrated, AmdIntegrated, NvidiaGtx, NvidiaRtx, AmdRadeonRx, NvidiaOther, AmdOther }

/// <summary>Raw values as read from WMI. VRAM is nullable: WMI AdapterRAM is capped at 4 GB and unreliable.</summary>
public sealed record HardwareSnapshot(
    string CpuName,
    int CpuCores,
    int CpuThreads,
    string GpuName,
    long? GpuVramMb,
    long TotalRamMb);

public sealed record HardwareClassification(
    CpuFamily Cpu,
    GpuFamily Gpu,
    bool HasDedicatedGpu,
    HardwareTier Tier,
    IReadOnlyList<string> Reasons);

/// <summary>
/// Turns detected hardware (i5, i7, Ryzen, GTX, RTX, RX, ...) into a family + tier with the
/// reasons shown to the user. Rule-based and transparent; no performance claims.
/// </summary>
public static class HardwareClassifier
{
    public static HardwareClassification Classify(HardwareSnapshot hw)
    {
        var cpu = DetectCpu(hw.CpuName);
        var gpu = DetectGpu(hw.GpuName);
        var dedicated = gpu is GpuFamily.NvidiaGtx or GpuFamily.NvidiaRtx or GpuFamily.AmdRadeonRx or GpuFamily.NvidiaOther;

        var reasons = new List<string>();
        int score = 0;

        score += CpuScore(cpu, hw.CpuThreads, reasons);
        score += GpuScore(gpu, hw.GpuName, reasons);
        score += RamScore(hw.TotalRamMb, reasons);

        // Unknown CPU and GPU => do not guess a tier.
        if (cpu == CpuFamily.Unknown && gpu == GpuFamily.Unknown)
        {
            reasons.Add("CPU and GPU could not be identified, so no tier is assigned.");
            return new HardwareClassification(cpu, gpu, dedicated, HardwareTier.Unknown, reasons);
        }

        var tier = score >= 8 ? HardwareTier.High : score >= 4 ? HardwareTier.Mid : HardwareTier.Low;
        reasons.Add($"Score {score}: {tier}-end by transparent rule set.");
        return new HardwareClassification(cpu, gpu, dedicated, tier, reasons);
    }

    public static CpuFamily DetectCpu(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return CpuFamily.Unknown;
        var n = name.ToLowerInvariant();

        if (Regex.IsMatch(n, @"ryzen\s*9")) return CpuFamily.AmdRyzen9;
        if (Regex.IsMatch(n, @"ryzen\s*7")) return CpuFamily.AmdRyzen7;
        if (Regex.IsMatch(n, @"ryzen\s*5")) return CpuFamily.AmdRyzen5;
        if (Regex.IsMatch(n, @"ryzen\s*3")) return CpuFamily.AmdRyzen3;
        if (n.Contains("amd")) return CpuFamily.AmdOther;

        if (Regex.IsMatch(n, @"core\(tm\)\s*i9|core\s*i9|core\s*ultra\s*9")) return CpuFamily.IntelCoreI9;
        if (Regex.IsMatch(n, @"core\(tm\)\s*i7|core\s*i7|core\s*ultra\s*7")) return CpuFamily.IntelCoreI7;
        if (Regex.IsMatch(n, @"core\(tm\)\s*i5|core\s*i5|core\s*ultra\s*5")) return CpuFamily.IntelCoreI5;
        if (Regex.IsMatch(n, @"core\(tm\)\s*i3|core\s*i3")) return CpuFamily.IntelCoreI3;
        if (n.Contains("celeron") || n.Contains("pentium")) return CpuFamily.IntelCeleronPentium;

        return CpuFamily.Unknown;
    }

    public static GpuFamily DetectGpu(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return GpuFamily.Unknown;
        var n = name.ToLowerInvariant();

        if (Regex.IsMatch(n, @"\brtx\b")) return GpuFamily.NvidiaRtx;
        if (Regex.IsMatch(n, @"\bgtx\b")) return GpuFamily.NvidiaGtx;
        if (n.Contains("nvidia") || n.Contains("geforce")) return GpuFamily.NvidiaOther;

        // Integrated AMD (Vega / "Radeon Graphics" on APUs) must be checked before discrete RX.
        if (Regex.IsMatch(n, @"\brx\s*\d{3,4}")) return GpuFamily.AmdRadeonRx;
        if (n.Contains("radeon") && (n.Contains("vega") || n.Contains("radeon graphics") || n.Contains("radeon(tm) graphics")))
            return GpuFamily.AmdIntegrated;
        if (n.Contains("radeon") || n.Contains("amd")) return GpuFamily.AmdOther;

        if (n.Contains("intel") && (n.Contains("uhd") || n.Contains("iris") || n.Contains("hd graphics") || n.Contains("xe graphics")))
            return GpuFamily.IntelIntegrated;

        return GpuFamily.Unknown;
    }

    private static int CpuScore(CpuFamily f, int threads, List<string> reasons)
    {
        int s = f switch
        {
            CpuFamily.IntelCeleronPentium => 0,
            CpuFamily.IntelCoreI3 or CpuFamily.AmdRyzen3 => 1,
            CpuFamily.IntelCoreI5 or CpuFamily.AmdRyzen5 => 3,
            CpuFamily.IntelCoreI7 or CpuFamily.AmdRyzen7 => 4,
            CpuFamily.IntelCoreI9 or CpuFamily.AmdRyzen9 => 5,
            CpuFamily.AmdOther => 1,
            _ => 1
        };
        if (threads >= 12) s += 1;
        else if (threads > 0 && threads < 4) s -= 1;
        reasons.Add($"CPU {f}, {threads} threads → {s} pts");
        return s;
    }

    private static int GpuScore(GpuFamily f, string name, List<string> reasons)
    {
        int s = f switch
        {
            GpuFamily.IntelIntegrated or GpuFamily.AmdIntegrated => 0,
            GpuFamily.NvidiaGtx => 3,
            GpuFamily.AmdRadeonRx => 3,
            GpuFamily.NvidiaRtx => 5,
            GpuFamily.NvidiaOther or GpuFamily.AmdOther => 2,
            _ => 0
        };
        reasons.Add($"GPU {f} ({name}) → {s} pts");
        return s;
    }

    private static int RamScore(long totalMb, List<string> reasons)
    {
        int s = totalMb >= 15_000 ? 3 : totalMb >= 7_500 ? 1 : 0;
        reasons.Add($"RAM {totalMb / 1024.0:0.#} GB → {s} pts");
        return s;
    }
}
