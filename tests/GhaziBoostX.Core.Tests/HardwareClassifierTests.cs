using GhaziBoostX.Core.Hardware;
using Xunit;

namespace GhaziBoostX.Core.Tests;

public class HardwareClassifierTests
{
    [Theory]
    [InlineData("Intel(R) Core(TM) i5-10400F CPU @ 2.90GHz", CpuFamily.IntelCoreI5)]
    [InlineData("Intel(R) Core(TM) i7-12700K", CpuFamily.IntelCoreI7)]
    [InlineData("AMD Ryzen 5 5600X 6-Core Processor", CpuFamily.AmdRyzen5)]
    [InlineData("AMD Ryzen 9 7950X", CpuFamily.AmdRyzen9)]
    [InlineData("Intel(R) Celeron(R) N4020", CpuFamily.IntelCeleronPentium)]
    [InlineData("", CpuFamily.Unknown)]
    public void DetectsCpuFamily(string name, CpuFamily expected) =>
        Assert.Equal(expected, HardwareClassifier.DetectCpu(name));

    [Theory]
    [InlineData("NVIDIA GeForce GTX 1650", GpuFamily.NvidiaGtx)]
    [InlineData("NVIDIA GeForce RTX 3060", GpuFamily.NvidiaRtx)]
    [InlineData("AMD Radeon RX 580 Series", GpuFamily.AmdRadeonRx)]
    [InlineData("AMD Radeon(TM) Vega 8 Graphics", GpuFamily.AmdIntegrated)]
    [InlineData("Intel(R) UHD Graphics 630", GpuFamily.IntelIntegrated)]
    [InlineData("", GpuFamily.Unknown)]
    public void DetectsGpuFamily(string name, GpuFamily expected) =>
        Assert.Equal(expected, HardwareClassifier.DetectGpu(name));

    [Fact]
    public void OfficePc_IsLowTier()
    {
        var hw = new HardwareSnapshot("Intel(R) Core(TM) i3-8100", 4, 4, "Intel(R) UHD Graphics 630", null, 8 * 1024);
        var result = HardwareClassifier.Classify(hw);
        Assert.Equal(HardwareTier.Low, result.Tier);
        Assert.False(result.HasDedicatedGpu);
    }

    [Fact]
    public void GamingPc_IsHighTier()
    {
        var hw = new HardwareSnapshot("AMD Ryzen 7 5800X", 8, 16, "NVIDIA GeForce RTX 3070", 8192, 32 * 1024);
        var result = HardwareClassifier.Classify(hw);
        Assert.Equal(HardwareTier.High, result.Tier);
        Assert.True(result.HasDedicatedGpu);
    }

    [Fact]
    public void UnidentifiableHardware_GetsUnknownTier_NotAGuess()
    {
        var hw = new HardwareSnapshot("Mystery CPU", 4, 8, "Mystery GPU", null, 16 * 1024);
        Assert.Equal(HardwareTier.Unknown, HardwareClassifier.Classify(hw).Tier);
    }
}
