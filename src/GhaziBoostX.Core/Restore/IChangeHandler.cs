namespace GhaziBoostX.Core.Restore;

/// <summary>
/// Knows how to undo one category of change. Each optimizer (power plan, process priority,
/// config file edit, DNS, ...) registers a handler for its own category.
/// </summary>
public interface IChangeHandler
{
    string Category { get; }

    /// <summary>Reverts the change. Must throw (not silently succeed) when the revert fails.</summary>
    Task RevertAsync(ChangeRecord record, CancellationToken cancellationToken);
}
