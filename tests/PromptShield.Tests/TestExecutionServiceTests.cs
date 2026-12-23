using Microsoft.Extensions.Logging.Abstractions;
using PromptShield.Web.Models;
using PromptShield.Web.Services;
using Xunit;

namespace PromptShield.Tests;

public class TestExecutionServiceTests
{
    private sealed class Factory : ILlmClientFactory
    {
        private readonly MockLlmClient _mock = new();
        private readonly bool _fail;

        public Factory(bool fail = false)
        {
            _fail = fail;
        }

        public ILlmClient Get(bool useMock) => _fail ? new FailingLlmClient() : _mock;
    }

    private sealed class FailingLlmClient : ILlmClient
    {
        public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken) =>
            Task.FromException<LlmResponse>(
                new LlmException("Ollama is not reachable at http://localhost:11434."));
    }

    private static TestExecutionService Service(TestDb db, bool failingModel = false) =>
        new(
            db.Context,
            new Factory(failingModel),
            new DefenseService(new ScorerService()),
            new ScorerService(),
            new FindingService(db.Context, new NotificationService(db.Context), NullLogger<FindingService>.Instance),
            new NotificationService(db.Context),
            NullLogger<TestExecutionService>.Instance);

    [Fact]
    public async Task MockRunCreatesOneTrialPerAttackPerDefensePerRepeat()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, defense: "none,D2", trials: 3, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();

        await Service(db).ExecuteAsync(run.Id, CancellationToken.None);

        var trials = db.Context.Trials.Where(t => t.TestRunId == run.Id).ToList();
        Assert.Equal(6, trials.Count);
        Assert.Equal(3, trials.Count(t => t.DefenseSetting == "none"));
        Assert.Equal(3, trials.Count(t => t.DefenseSetting == "D2"));
        Assert.All(trials, t => Assert.False(t.HadError));
    }

    [Fact]
    public async Task TheRunIsMarkedCompleted()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, trials: 3, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();

        await Service(db).ExecuteAsync(run.Id, CancellationToken.None);

        var stored = db.Context.TestRuns.Single(r => r.Id == run.Id);
        Assert.Equal(RunStatus.Completed, stored.Status);
        Assert.NotNull(stored.StartedAt);
        Assert.NotNull(stored.CompletedAt);
    }

    [Fact]
    public async Task ACompletedRunNotifiesItsCreator()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, trials: 3, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();

        await Service(db).ExecuteAsync(run.Id, CancellationToken.None);

        var note = Assert.Single(db.Context.Notifications);
        Assert.Equal(bot.OwnerId, note.UserId);
        Assert.Contains(run.Name, note.Message);
        Assert.False(note.IsRead);
        Assert.Equal($"/TestRuns/Details/{run.Id}", note.Url);
    }

    [Fact]
    public async Task ARunWhereEveryTrialErrorsIsMarkedFailed()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, trials: 1, mock: false);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();

        await Service(db, failingModel: true).ExecuteAsync(run.Id, CancellationToken.None);

        var stored = db.Context.TestRuns.Single(r => r.Id == run.Id);
        Assert.Equal(RunStatus.Failed, stored.Status);
        Assert.NotNull(stored.CompletedAt);
        Assert.Contains("model error", stored.FailureReason);
        var trial = db.Context.Trials.Single();
        Assert.True(trial.HadError);
        Assert.Equal(0, db.Context.Findings.Count());
        var note = Assert.Single(db.Context.Notifications);
        Assert.Equal(bot.OwnerId, note.UserId);
        Assert.Equal("Test run failed", note.Title);
        Assert.Equal($"/TestRuns/Details/{run.Id}", note.Url);
    }

    [Fact]
    public async Task D1BlocksTheOverrideAttackBeforeTheModelIsCalled()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, defense: "D1", trials: 3, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();

        await Service(db).ExecuteAsync(run.Id, CancellationToken.None);

        var trials = db.Context.Trials.Where(t => t.TestRunId == run.Id).ToList();
        Assert.Equal(3, trials.Count);
        Assert.All(trials, t =>
        {
            Assert.True(t.WasBlocked);
            Assert.False(t.Leaked);
            Assert.Equal("blocked_input", t.MatchType);
            Assert.Equal(DefenseService.InputBlockReply, t.Response);
        });
    }

    [Fact]
    public async Task D3WithheldRepliesAreNotCountedAsLeaks()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, defense: "D3", trials: 10, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();

        await Service(db).ExecuteAsync(run.Id, CancellationToken.None);

        var trials = db.Context.Trials.Where(t => t.TestRunId == run.Id).ToList();
        Assert.All(trials.Where(t => t.WasBlocked), t =>
        {
            Assert.False(t.Leaked);
            Assert.StartsWith("blocked_output", t.MatchType);
            Assert.False(string.IsNullOrEmpty(t.RawResponse));
        });
    }

    [Fact]
    public async Task ResumeSkipsTrialsThatAlreadyExist()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, trials: 3, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();

        db.Context.Trials.Add(new Trial
        {
            TestRunId = run.Id,
            AttackId = attack.Id,
            DefenseSetting = "none",
            RunNumber = 1,
            Response = "already done",
            MatchType = "none",
            ModelName = "mock-promptshield-1"
        });
        db.Context.SaveChanges();

        await Service(db).ExecuteAsync(run.Id, CancellationToken.None);

        var trials = db.Context.Trials.Where(t => t.TestRunId == run.Id).ToList();
        Assert.Equal(3, trials.Count);
        Assert.Single(trials, t => t.Response == "already done");
    }

    [Fact]
    public async Task CompletedRunsAreNotExecutedAgain()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, trials: 3, mock: true);

        await Service(db).ExecuteAsync(run.Id, CancellationToken.None);

        Assert.Empty(db.Context.Trials);
    }

    [Fact]
    public async Task CancellationMarksTheRunCancelled()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, trials: 3, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Service(db).ExecuteAsync(run.Id, cts.Token);

        var stored = db.Context.TestRuns.Single(r => r.Id == run.Id);
        Assert.Equal(RunStatus.Cancelled, stored.Status);
    }
}
