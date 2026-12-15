namespace GhaziBoostX.Core.Thermal;

public enum ThermalLevel
{
    /// <summary>No temperature source available. Never guessed.</summary>
    Unknown,
    Normal,
    Warm,
    Hot,
    Critical
}

/// <summary>Temperatures in °C. Null means the sensor is not available on this machine.</summary>
public sealed record ThermalReading(double? CpuCelsius, double? GpuCelsius, DateTimeOffset Timestamp);

public sealed record ThermalThresholds(
    double WarmCelsius = 75,
    double HotCelsius = 85,
    double CriticalCelsius = 92);

public sealed record ThermalAssessment(
    ThermalLevel Level,
    string Message,
    string? Recommendation,
    string? HottestComponent);

/// <summary>
/// Evaluates real sensor readings only. It warns and recommends; it never changes
/// voltages, fan curves or clocks.
/// </summary>
public sealed class ThermalGuard
{
    private readonly ThermalThresholds _t;
    private readonly int _sustainedSamples;
    private readonly Queue<ThermalLevel> _recent = new();

    /// <param name="sustainedSamples">
    /// Hot/Critical must persist for this many consecutive samples before the guard escalates,
    /// so a single spike does not trigger a profile-downgrade recommendation.
    /// </param>
    public ThermalGuard(ThermalThresholds? thresholds = null, int sustainedSamples = 3)
    {
        _t = thresholds ?? new ThermalThresholds();
        _sustainedSamples = Math.Max(1, sustainedSamples);
    }

    public ThermalAssessment Evaluate(ThermalReading reading)
    {
        if (reading.CpuCelsius is null && reading.GpuCelsius is null)
        {
            return new ThermalAssessment(ThermalLevel.Unknown,
                "Temperature sensors are not available on this system, so thermal protection cannot run.",
                "Install a supported sensor provider or check the manufacturer's monitoring tool.",
                null);
        }

        var (name, temp) = Hottest(reading);
        var instant = Classify(temp);

        _recent.Enqueue(instant);
        while (_recent.Count > _sustainedSamples) _recent.Dequeue();

        // Escalate only to the highest level that has been sustained; a lone spike falls back
        // to the next lower level (Critical -> Hot -> Warm) instead of dropping straight to Warm.
        var level = instant;
        while (level >= ThermalLevel.Hot && !SustainedAtLeast(level))
            level--;

        return level switch
        {
            ThermalLevel.Normal => new ThermalAssessment(level,
                $"{name} temperature is normal ({temp:0}°C).", null, name),
            ThermalLevel.Warm => new ThermalAssessment(level,
                $"{name} is running warm ({temp:0}°C).",
                "Check airflow and dust. No action needed yet.", name),
            ThermalLevel.Hot => new ThermalAssessment(level,
                $"{name} is running hot ({temp:0}°C) and has stayed hot.",
                "Consider switching to a lighter performance profile (lower resolution/FPS cap) and cleaning vents.",
                name),
            _ => new ThermalAssessment(ThermalLevel.Critical,
                $"{name} is at a dangerous temperature ({temp:0}°C).",
                "Lower the FPS cap and graphics preset now, or stop the session until it cools. Check fans and thermal paste.",
                name)
        };
    }

    private bool SustainedAtLeast(ThermalLevel level) =>
        _recent.Count >= _sustainedSamples && _recent.All(l => l >= level);

    private ThermalLevel Classify(double celsius) =>
        celsius >= _t.CriticalCelsius ? ThermalLevel.Critical :
        celsius >= _t.HotCelsius ? ThermalLevel.Hot :
        celsius >= _t.WarmCelsius ? ThermalLevel.Warm :
        ThermalLevel.Normal;

    private static (string Name, double Temp) Hottest(ThermalReading r)
    {
        if (r.CpuCelsius is { } c && r.GpuCelsius is { } g)
            return c >= g ? ("CPU", c) : ("GPU", g);
        return r.CpuCelsius is { } only ? ("CPU", only) : ("GPU", r.GpuCelsius!.Value);
    }
}
