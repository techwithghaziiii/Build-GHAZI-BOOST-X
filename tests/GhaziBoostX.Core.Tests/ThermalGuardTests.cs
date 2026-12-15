using GhaziBoostX.Core.Thermal;
using Xunit;

namespace GhaziBoostX.Core.Tests;

public class ThermalGuardTests
{
    private static ThermalReading R(double? cpu, double? gpu) => new(cpu, gpu, DateTimeOffset.UtcNow);

    [Fact]
    public void NoSensors_ReturnsUnknown_NeverAGuessedTemperature()
    {
        var result = new ThermalGuard().Evaluate(R(null, null));
        Assert.Equal(ThermalLevel.Unknown, result.Level);
    }

    [Fact]
    public void CoolSystem_IsNormal_WithNoRecommendation()
    {
        var result = new ThermalGuard().Evaluate(R(55, 60));
        Assert.Equal(ThermalLevel.Normal, result.Level);
        Assert.Null(result.Recommendation);
        Assert.Equal("GPU", result.HottestComponent);
    }

    [Fact]
    public void SingleHotSpike_DoesNotEscalate()
    {
        var guard = new ThermalGuard(sustainedSamples: 3);
        var result = guard.Evaluate(R(90, 50));
        Assert.Equal(ThermalLevel.Warm, result.Level);
    }

    [Fact]
    public void SustainedHot_EscalatesAndRecommendsLighterProfile()
    {
        var guard = new ThermalGuard(sustainedSamples: 3);
        guard.Evaluate(R(88, 50));
        guard.Evaluate(R(88, 50));
        var result = guard.Evaluate(R(88, 50));

        Assert.Equal(ThermalLevel.Hot, result.Level);
        Assert.Contains("lighter", result.Recommendation);
        Assert.Equal("CPU", result.HottestComponent);
    }

    [Fact]
    public void SustainedCritical_IsCritical()
    {
        var guard = new ThermalGuard(sustainedSamples: 2);
        guard.Evaluate(R(null, 95));
        var result = guard.Evaluate(R(null, 95));
        Assert.Equal(ThermalLevel.Critical, result.Level);
    }

    [Fact]
    public void CriticalSpikeAfterSustainedHot_ReportsHot_NotWarm()
    {
        var guard = new ThermalGuard(sustainedSamples: 3);
        guard.Evaluate(R(88, 50));
        guard.Evaluate(R(88, 50));
        var result = guard.Evaluate(R(95, 50));
        Assert.Equal(ThermalLevel.Hot, result.Level);
    }

    [Fact]
    public void OnlyOneSensorAvailable_StillWorks()
    {
        var result = new ThermalGuard().Evaluate(R(null, 50));
        Assert.Equal(ThermalLevel.Normal, result.Level);
        Assert.Equal("GPU", result.HottestComponent);
    }
}
