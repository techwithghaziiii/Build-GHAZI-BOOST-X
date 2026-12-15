namespace GhaziBoostX.Core.Restore;

/// <summary>
/// One reversible change made by GHAZI BOOST X. Previous and new values are both stored
/// so the change can be undone later (Emergency Restore).
/// </summary>
public sealed record ChangeRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Handler key, e.g. "PowerPlan", "ProcessPriority", "GameConfigFile", "Dns".</summary>
    public required string Category { get; init; }

    /// <summary>Human-readable target, e.g. the setting name or file path.</summary>
    public required string Target { get; init; }

    public string? PreviousValue { get; init; }
    public string? NewValue { get; init; }

    /// <summary>Optional extra data a handler needs to revert (e.g. backup file path).</summary>
    public string? BackupReference { get; init; }

    public bool Reverted { get; set; }
    public DateTimeOffset? RevertedAt { get; set; }
    public string? RevertError { get; set; }
}
