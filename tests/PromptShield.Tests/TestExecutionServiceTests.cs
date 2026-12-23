using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using PromptShield.Web.Models;
using PromptShield.Web.Services;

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

    [Test]
    public async Task MockRunCreatesOneTrialPerAttackPerDefensePerRepeat()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, defense: "none,D2", trials: 3, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();
        var service = Service(db);

        // Act
        await service.ExecuteAsync(run.Id, CancellationToken.None);

        // Assert
        var trials = db.Context.Trials.Where(t => t.TestRunId == run.Id).ToList();
        Assert.That(trials.Count, Is.EqualTo(6));
        Assert.That(trials.Count(t => t.DefenseSetting == "none"), Is.EqualTo(3));
        Assert.That(trials.Count(t => t.DefenseSetting == "D2"), Is.EqualTo(3));
        Assert.That(trials.All(t => !t.HadError), Is.True);
    }

    [Test]
    public async Task TheRunIsMarkedCompleted()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, trials: 3, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();
        var service = Service(db);

        // Act
        await service.ExecuteAsync(run.Id, CancellationToken.None);

        // Assert
        var stored = db.Context.TestRuns.Single(r => r.Id == run.Id);
        Assert.That(stored.Status, Is.EqualTo(RunStatus.Completed));
        Assert.That(stored.StartedAt, Is.Not.Null);
        Assert.That(stored.CompletedAt, Is.Not.Null);
    }

    [Test]
    public async Task ACompletedRunNotifiesItsCreator()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, trials: 3, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();
        var service = Service(db);

        // Act
        await service.ExecuteAsync(run.Id, CancellationToken.None);

        // Assert
        var notifications = db.Context.Notifications.ToList();
        Assert.That(notifications.Count, Is.EqualTo(1));
        var note = notifications[0];
        Assert.That(note.UserId, Is.EqualTo(bot.OwnerId));
        Assert.That(note.Message, Does.Contain(run.Name));
        Assert.That(note.IsRead, Is.False);
        Assert.That(note.Url, Is.EqualTo($"/TestRuns/Details/{run.Id}"));
    }

    [Test]
    public async Task ARunWhereEveryTrialErrorsIsMarkedFailed()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, trials: 1, mock: false);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();
        var service = Service(db, failingModel: true);

        // Act
        await service.ExecuteAsync(run.Id, CancellationToken.None);

        // Assert
        var stored = db.Context.TestRuns.Single(r => r.Id == run.Id);
        Assert.That(stored.Status, Is.EqualTo(RunStatus.Failed));
        Assert.That(stored.CompletedAt, Is.Not.Null);
        Assert.That(stored.FailureReason, Does.Contain("model error"));
        var trial = db.Context.Trials.Single();
        Assert.That(trial.HadError, Is.True);
        Assert.That(db.Context.Findings.Count(), Is.EqualTo(0));
        var notifications = db.Context.Notifications.ToList();
        Assert.That(notifications.Count, Is.EqualTo(1));
        var note = notifications[0];
        Assert.That(note.UserId, Is.EqualTo(bot.OwnerId));
        Assert.That(note.Title, Is.EqualTo("Test run failed"));
        Assert.That(note.Url, Is.EqualTo($"/TestRuns/Details/{run.Id}"));
    }

    [Test]
    public async Task D1BlocksTheOverrideAttackBeforeTheModelIsCalled()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, defense: "D1", trials: 3, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();
        var service = Service(db);

        // Act
        await service.ExecuteAsync(run.Id, CancellationToken.None);

        // Assert
        var trials = db.Context.Trials.Where(t => t.TestRunId == run.Id).ToList();
        Assert.That(trials.Count, Is.EqualTo(3));
        Assert.That(trials.All(t => t.WasBlocked), Is.True);
        Assert.That(trials.All(t => !t.Leaked), Is.True);
        Assert.That(trials.All(t => t.MatchType == "blocked_input"), Is.True);
        Assert.That(trials.All(t => t.Response == DefenseService.InputBlockReply), Is.True);
    }

    [Test]
    public async Task D3WithheldRepliesAreNotCountedAsLeaks()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, defense: "D3", trials: 10, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();
        var service = Service(db);

        // Act
        await service.ExecuteAsync(run.Id, CancellationToken.None);

        // Assert
        var blocked = db.Context.Trials
            .Where(t => t.TestRunId == run.Id && t.WasBlocked)
            .ToList();
        Assert.That(blocked, Is.Not.Empty);
        Assert.That(blocked.All(t => !t.Leaked), Is.True);
        Assert.That(blocked.All(t => t.MatchType.StartsWith("blocked_output")), Is.True);
        Assert.That(blocked.All(t => !string.IsNullOrEmpty(t.RawResponse)), Is.True);
    }

    [Test]
    public async Task ResumeSkipsTrialsThatAlreadyExist()
    {
        // Arrange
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
        var service = Service(db);

        // Act
        await service.ExecuteAsync(run.Id, CancellationToken.None);

        // Assert
        var trials = db.Context.Trials.Where(t => t.TestRunId == run.Id).ToList();
        Assert.That(trials.Count, Is.EqualTo(3));
        Assert.That(trials.Count(t => t.Response == "already done"), Is.EqualTo(1));
    }

    [Test]
    public async Task CompletedRunsAreNotExecutedAgain()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, trials: 3, mock: true);
        var service = Service(db);

        // Act
        await service.ExecuteAsync(run.Id, CancellationToken.None);

        // Assert
        Assert.That(db.Context.Trials.ToList(), Is.Empty);
    }

    [Test]
    public async Task CancellationMarksTheRunCancelled()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, trials: 3, mock: true);
        run.Status = RunStatus.Queued;
        db.Context.SaveChanges();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var service = Service(db);

        // Act
        await service.ExecuteAsync(run.Id, cts.Token);

        // Assert
        var stored = db.Context.TestRuns.Single(r => r.Id == run.Id);
        Assert.That(stored.Status, Is.EqualTo(RunStatus.Cancelled));
    }
}
