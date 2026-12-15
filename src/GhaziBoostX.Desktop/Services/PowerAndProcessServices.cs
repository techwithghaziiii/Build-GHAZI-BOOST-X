using System.Diagnostics;
using System.Text.RegularExpressions;
using GhaziBoostX.Core.Restore;
using GhaziBoostX.Core.Windows;

namespace GhaziBoostX.Desktop.Services;

public static class CommandRunner
{
    /// <summary>Runs a fixed executable with fixed arguments (no shell, no user-built command lines).</summary>
    public static async Task<(int ExitCode, string Output)> RunAsync(string exe, string args, int timeoutMs = 10000)
    {
        var psi = new ProcessStartInfo(exe, args)
        { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {exe}");
        var outTask = p.StandardOutput.ReadToEndAsync();
        var errTask = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(timeoutMs);
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw new TimeoutException($"{exe} timed out."); }
        return (p.ExitCode, await outTask + await errTask);
    }
}

public sealed class PowerPlanService
{
    private static readonly Regex GuidPattern = new(@"^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private readonly ChangeJournal _journal;

    public PowerPlanService(ChangeJournal journal) => _journal = journal;

    public async Task<IReadOnlyList<PowerPlan>> ListAsync() =>
        PowerCfgParser.ParseList((await CommandRunner.RunAsync("powercfg", "/list")).Output);

    public async Task<PowerPlan?> GetActiveAsync() =>
        PowerCfgParser.ParseActive((await CommandRunner.RunAsync("powercfg", "/getactivescheme")).Output);

    /// <summary>Switches plan and journals previous+new. Returns false (no change made) if already active.</summary>
    public async Task<bool> SetActiveAsync(PowerPlan target)
    {
        var current = await GetActiveAsync() ?? throw new InvalidOperationException("Could not read the current power plan.");
        if (current.Guid == target.Guid) return false;

        await SetGuidAsync(target.Guid);
        _journal.Record(new ChangeRecord
        {
            Category = PowerPlanHandler.CategoryName,
            Target = "Windows power plan",
            PreviousValue = current.Guid,
            NewValue = target.Guid
        });
        return true;
    }

    internal static async Task SetGuidAsync(string guid)
    {
        if (!GuidPattern.IsMatch(guid)) throw new ArgumentException("Invalid power plan id.");
        var (code, output) = await CommandRunner.RunAsync("powercfg", $"/setactive {guid}");
        if (code != 0) throw new InvalidOperationException($"powercfg failed: {output.Trim()}");
    }
}

public sealed class PowerPlanHandler : IChangeHandler
{
    public const string CategoryName = "PowerPlan";
    public string Category => CategoryName;

    public Task RevertAsync(ChangeRecord record, CancellationToken ct) =>
        string.IsNullOrEmpty(record.PreviousValue)
            ? throw new InvalidOperationException("No previous power plan was stored.")
            : PowerPlanService.SetGuidAsync(record.PreviousValue);
}

public sealed record AffectedProcess(int Id, string Name, string Path);

public sealed class ProcessPriorityService
{
    private readonly ChangeJournal _journal;
    public ProcessPriorityService(ChangeJournal journal) => _journal = journal;

    /// <summary>Raises priority only for processes already verified as belonging to the GameLoop install.</summary>
    public IReadOnlyList<AffectedProcess> Apply(IEnumerable<Process> verified, ProcessPriorityClass target)
    {
        var changed = new List<AffectedProcess>();
        foreach (var p in verified)
        {
            try
            {
                var previous = p.PriorityClass;
                if (previous == target) continue;
                p.PriorityClass = target;
                _journal.Record(new ChangeRecord
                {
                    Category = ProcessPriorityHandler.CategoryName,
                    Target = $"{p.Id}|{p.ProcessName}|{p.StartTime.ToUniversalTime():O}",
                    PreviousValue = previous.ToString(),
                    NewValue = target.ToString()
                });
                changed.Add(new AffectedProcess(p.Id, p.ProcessName, ""));
            }
            catch (Exception ex) { Infrastructure.Log.Error($"Priority change failed for pid {p.Id}", ex); }
        }
        return changed;
    }
}

public sealed class ProcessPriorityHandler : IChangeHandler
{
    public const string CategoryName = "ProcessPriority";
    public string Category => CategoryName;

    public Task RevertAsync(ChangeRecord record, CancellationToken ct)
    {
        var parts = record.Target.Split('|');
        if (parts.Length != 3 || !int.TryParse(parts[0], out var pid)) throw new InvalidOperationException("Malformed process record.");
        if (!Enum.TryParse<ProcessPriorityClass>(record.PreviousValue, out var previous)) throw new InvalidOperationException("Stored priority is invalid.");

        Process p;
        try { p = Process.GetProcessById(pid); }
        catch (ArgumentException) { return Task.CompletedTask; } // process already ended: priority died with it

        using (p)
        {
            // PID reuse guard: same name AND same start time, otherwise it is a different process.
            if (!p.ProcessName.Equals(parts[1], StringComparison.OrdinalIgnoreCase) ||
                p.StartTime.ToUniversalTime().ToString("O") != parts[2])
                return Task.CompletedTask;
            p.PriorityClass = previous;
        }
        return Task.CompletedTask;
    }
}
