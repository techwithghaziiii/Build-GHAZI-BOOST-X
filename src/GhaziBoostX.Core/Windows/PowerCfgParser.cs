using System.Text.RegularExpressions;

namespace GhaziBoostX.Core.Windows;

public sealed record PowerPlan(string Guid, string Name, bool IsActive);

/// <summary>Parses `powercfg /list` and `powercfg /getactivescheme` output (GUID and parentheses are locale-independent).</summary>
public static class PowerCfgParser
{
    public const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    public const string HighPerformanceGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    public const string UltimatePerformanceGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";

    private static readonly Regex Line = new(
        @"(?<guid>[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})\s+\((?<name>.+?)\)(?<star>\s*\*)?",
        RegexOptions.Compiled);

    public static IReadOnlyList<PowerPlan> ParseList(string output)
    {
        var plans = new List<PowerPlan>();
        foreach (var raw in output.Split('\n'))
        {
            var m = Line.Match(raw);
            if (!m.Success) continue;
            plans.Add(new PowerPlan(m.Groups["guid"].Value.ToLowerInvariant(), m.Groups["name"].Value.Trim(), m.Groups["star"].Success));
        }
        return plans;
    }

    public static PowerPlan? ParseActive(string output)
    {
        var m = Line.Match(output);
        return m.Success
            ? new PowerPlan(m.Groups["guid"].Value.ToLowerInvariant(), m.Groups["name"].Value.Trim(), true)
            : null;
    }
}
