using System.Text.Json;

namespace GhaziBoostX.Core.Restore;

public sealed record RestoreItemResult(ChangeRecord Record, bool Success, string? Error);

public sealed record RestoreReport(IReadOnlyList<RestoreItemResult> Items)
{
    public int Succeeded => Items.Count(i => i.Success);
    public int Failed => Items.Count(i => !i.Success);
    public bool NothingToRestore => Items.Count == 0;
}

/// <summary>
/// Persistent journal of every change the app makes. Powers "Undo last optimization"
/// and the one-click Emergency Restore.
/// </summary>
public sealed class ChangeJournal
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _filePath;
    private readonly Dictionary<string, IChangeHandler> _handlers;
    private readonly List<ChangeRecord> _records = new();
    private readonly object _gate = new();

    public ChangeJournal(string filePath, IEnumerable<IChangeHandler> handlers)
    {
        _filePath = filePath;
        _handlers = handlers.ToDictionary(h => h.Category, StringComparer.OrdinalIgnoreCase);
        Load();
    }

    public IReadOnlyList<ChangeRecord> Records
    {
        get { lock (_gate) return _records.ToList(); }
    }

    public IReadOnlyList<ChangeRecord> Pending
    {
        get { lock (_gate) return _records.Where(r => !r.Reverted).ToList(); }
    }

    /// <summary>Records a change that was ALREADY applied successfully. Persists immediately.</summary>
    public void Record(ChangeRecord record)
    {
        lock (_gate)
        {
            _records.Add(record);
            Save();
        }
    }

    public Task<RestoreReport> UndoLastAsync(CancellationToken ct = default) =>
        RevertAsync(Pending.TakeLast(1).ToList(), ct);

    /// <summary>Emergency Restore: reverts every not-yet-reverted change, newest first.</summary>
    public Task<RestoreReport> RestoreAllAsync(CancellationToken ct = default) =>
        RevertAsync(Pending.Reverse().ToList(), ct);

    private async Task<RestoreReport> RevertAsync(IReadOnlyList<ChangeRecord> toRevert, CancellationToken ct)
    {
        var results = new List<RestoreItemResult>();

        // Newest first so dependent changes unwind in the right order.
        foreach (var record in toRevert.OrderByDescending(r => r.Timestamp))
        {
            ct.ThrowIfCancellationRequested();

            if (!_handlers.TryGetValue(record.Category, out var handler))
            {
                var msg = $"No restore handler registered for category '{record.Category}'.";
                MarkFailed(record, msg);
                results.Add(new RestoreItemResult(record, false, msg));
                continue;
            }

            try
            {
                await handler.RevertAsync(record, ct).ConfigureAwait(false);
                lock (_gate)
                {
                    record.Reverted = true;
                    record.RevertedAt = DateTimeOffset.UtcNow;
                    record.RevertError = null;
                    Save();
                }
                results.Add(new RestoreItemResult(record, true, null));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // A failed revert stays pending so the user can retry; it is never reported as success.
                MarkFailed(record, ex.Message);
                results.Add(new RestoreItemResult(record, false, ex.Message));
            }
        }

        return new RestoreReport(results);
    }

    private void MarkFailed(ChangeRecord record, string error)
    {
        lock (_gate)
        {
            record.RevertError = error;
            Save();
        }
    }

    private void Load()
    {
        if (!File.Exists(_filePath)) return;
        var json = File.ReadAllText(_filePath);
        var loaded = JsonSerializer.Deserialize<List<ChangeRecord>>(json, JsonOptions);
        if (loaded != null) _records.AddRange(loaded);
    }

    private void Save()
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        // Write to temp then replace, so a crash mid-write cannot corrupt the journal.
        var tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_records, JsonOptions));
        File.Move(tmp, _filePath, overwrite: true);
    }
}
