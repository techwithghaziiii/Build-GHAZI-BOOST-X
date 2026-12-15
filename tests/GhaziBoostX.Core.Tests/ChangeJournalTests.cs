using GhaziBoostX.Core.Restore;
using Xunit;

namespace GhaziBoostX.Core.Tests;

public class ChangeJournalTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gbx-tests-" + Guid.NewGuid());

    public ChangeJournalTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private sealed class FakeHandler : IChangeHandler
    {
        public string Category => "PowerPlan";
        public List<string> Reverted { get; } = new();
        public bool Fail { get; set; }

        public Task RevertAsync(ChangeRecord record, CancellationToken ct)
        {
            if (Fail) throw new InvalidOperationException("access denied");
            Reverted.Add(record.Target);
            return Task.CompletedTask;
        }
    }

    private static ChangeRecord Rec(string target, string category = "PowerPlan") =>
        new() { Category = category, Target = target, PreviousValue = "old", NewValue = "new" };

    [Fact]
    public async Task RestoreAll_RevertsNewestFirst_AndMarksReverted()
    {
        var handler = new FakeHandler();
        var journal = new ChangeJournal(Path.Combine(_dir, "j.json"), new[] { handler });
        journal.Record(Rec("first") with { Timestamp = DateTimeOffset.UtcNow.AddMinutes(-2) });
        journal.Record(Rec("second") with { Timestamp = DateTimeOffset.UtcNow.AddMinutes(-1) });

        var report = await journal.RestoreAllAsync();

        Assert.Equal(2, report.Succeeded);
        Assert.Equal(new[] { "second", "first" }, handler.Reverted);
        Assert.Empty(journal.Pending);
    }

    [Fact]
    public async Task FailedRevert_StaysPending_AndIsReportedAsFailure()
    {
        var handler = new FakeHandler { Fail = true };
        var journal = new ChangeJournal(Path.Combine(_dir, "j.json"), new[] { handler });
        journal.Record(Rec("x"));

        var report = await journal.RestoreAllAsync();

        Assert.Equal(1, report.Failed);
        Assert.Single(journal.Pending);
        Assert.Equal("access denied", journal.Pending[0].RevertError);
    }

    [Fact]
    public async Task UnknownCategory_IsReportedAsFailure_NotSilentlyIgnored()
    {
        var journal = new ChangeJournal(Path.Combine(_dir, "j.json"), new[] { new FakeHandler() });
        journal.Record(Rec("x", category: "Mystery"));

        var report = await journal.RestoreAllAsync();

        Assert.Equal(1, report.Failed);
        Assert.Single(journal.Pending);
    }

    [Fact]
    public async Task UndoLast_RevertsOnlyTheNewestChange()
    {
        var handler = new FakeHandler();
        var journal = new ChangeJournal(Path.Combine(_dir, "j.json"), new[] { handler });
        journal.Record(Rec("a"));
        journal.Record(Rec("b"));

        await journal.UndoLastAsync();

        Assert.Equal(new[] { "b" }, handler.Reverted);
        Assert.Single(journal.Pending);
    }

    [Fact]
    public async Task Journal_SurvivesRestart()
    {
        var path = Path.Combine(_dir, "j.json");
        var first = new ChangeJournal(path, new[] { new FakeHandler() });
        first.Record(Rec("persisted"));

        var handler = new FakeHandler();
        var second = new ChangeJournal(path, new[] { handler });
        await second.RestoreAllAsync();

        Assert.Equal(new[] { "persisted" }, handler.Reverted);
    }

    [Fact]
    public async Task RestoreAll_WithNothingPending_ReportsNothingToRestore()
    {
        var journal = new ChangeJournal(Path.Combine(_dir, "j.json"), new[] { new FakeHandler() });
        var report = await journal.RestoreAllAsync();
        Assert.True(report.NothingToRestore);
    }
}
