using GhaziBoostX.Core.Hardware;
using Xunit;

namespace GhaziBoostX.Core.Tests;

public class NvidiaSmiParserTests
{
    [Fact]
    public void ParsesNormalLine()
    {
        var r = NvidiaSmiParser.Parse("37, 61, 1024, 8192\n");
        Assert.NotNull(r);
        Assert.Equal(37, r!.UsagePercent);
        Assert.Equal(61, r.TemperatureCelsius);
        Assert.Equal(1024, r.MemoryUsedMb);
        Assert.Equal(8192, r.MemoryTotalMb);
    }

    [Fact]
    public void NotAvailableFields_BecomeNull()
    {
        var r = NvidiaSmiParser.Parse("[N/A], 55, [N/A], 4096");
        Assert.NotNull(r);
        Assert.Null(r!.UsagePercent);
        Assert.Equal(55, r.TemperatureCelsius);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("NVIDIA-SMI has failed because it couldn't communicate with the NVIDIA driver.")]
    [InlineData("[N/A], [N/A], [N/A], [N/A]")]
    public void UnusableOutput_ReturnsNull(string? text) => Assert.Null(NvidiaSmiParser.Parse(text));
}
