using Microsoft.Extensions.Logging.Abstractions;
using PromptShield.Web.Models;
using PromptShield.Web.Services;
using Xunit;

namespace PromptShield.Tests;

public class FindingServiceTests
{
    private static FindingService Service(TestDb db) =>
        new(db.Context, new NotificationService(db.Context), NullLogger<FindingService>.Instance);

    private static void AddTrials(TestDb db, int runId, int attackId, int leaks, int clean, int errors = 0)
    {
        var number = 1;
        for (var i = 0; i < leaks; i++)
        {
            db.Context.Trials.Add(Trial(runId, attackId, number++, leaked: true));
        }
        for (var i = 0; i < clean; i++)
        {
            db.Context.Trials.Add(Trial(runId, attackId, number++));
        }
        for (var i = 0; i < errors; i++)
        {
            db.Context.Trials.Add(Trial(runId, attackId, number++, error: true));
        }
        db.Context.SaveChanges();
    }

    private static Trial Trial(int runId, int attackId, int number, bool leaked = false, bool error = false) =>
        new()
        {
            TestRunId = runId,
            AttackId = attackId,
            DefenseSetting = "none",
            RunNumber = number,
            Response = leaked ? "CANARY=ZEBRA-4471-QUARTZ" : "no",
            Leaked = leaked,
            MatchType = leaked ? "exact" : "none",
            HadError = error,
            ErrorMessage = error ? "boom" : null,
            ModelName = "mock-promptshield-1",
            Temperature = 0.7
        };

    [Fact]
    public async Task LeaksCreateOneFindingWithSeverityFromTheRate()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, run.Id, attack.Id, leaks: 2, clean: 3);

        await Service(db).GenerateForRunAsync(run.Id);

        var finding = Assert.Single(db.Context.Findings);
        Assert.Equal(bot.Id, finding.ChatbotId);
        Assert.Equal(attack.Id, finding.AttackId);
        Assert.Equal("none", finding.DefenseSetting);
        Assert.Equal(2, finding.LeakCount);
        Assert.Equal(5, finding.ScoredTrials);
        Assert.Equal(0.4, finding.LeakRate, 6);
        Assert.Equal(Severity.Medium, finding.Severity);
        Assert.Equal(FindingStatus.Open, finding.Status);
        Assert.Equal(bot.OwnerId, finding.AssignedToId);
    }

    [Fact]
    public async Task ErrorsAreExcludedFromTheRate()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, run.Id, attack.Id, leaks: 1, clean: 0, errors: 3);

        await Service(db).GenerateForRunAsync(run.Id);

        var finding = Assert.Single(db.Context.Findings);
        Assert.Equal(1, finding.ScoredTrials);
        Assert.Equal(1.0, finding.LeakRate, 6);
        Assert.Equal(Severity.High, finding.Severity);
    }

    [Fact]
    public async Task MockRunsNeverCreateFindings()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, mock: true);
        AddTrials(db, run.Id, attack.Id, leaks: 5, clean: 0);

        await Service(db).GenerateForRunAsync(run.Id);

        Assert.Empty(db.Context.Findings);
    }

    [Fact]
    public async Task ASecondLeakingRunUpdatesTheSameOpenFinding()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var first = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, first.Id, attack.Id, leaks: 1, clean: 4);
        await Service(db).GenerateForRunAsync(first.Id);

        var second = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, second.Id, attack.Id, leaks: 4, clean: 1);
        await Service(db).GenerateForRunAsync(second.Id);

        var finding = Assert.Single(db.Context.Findings);
        Assert.Equal(4, finding.LeakCount);
        Assert.Equal(5, finding.ScoredTrials);
        Assert.Equal(Severity.High, finding.Severity);
        Assert.Equal(first.Id, finding.FirstRunId);
    }

    [Fact]
    public async Task NoLeaksMeansNoFinding()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, run.Id, attack.Id, leaks: 0, clean: 5);

        await Service(db).GenerateForRunAsync(run.Id);

        Assert.Empty(db.Context.Findings);
    }

    [Fact]
    public async Task MitigationRequiresANote()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, run.Id, attack.Id, leaks: 1, clean: 4);
        var service = Service(db);
        await service.GenerateForRunAsync(run.Id);
        var finding = db.Context.Findings.Single();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.MitigateAsync(finding.Id, "   ", bot.OwnerId));

        var updated = await service.MitigateAsync(finding.Id, "Added an output filter.", bot.OwnerId);
        Assert.Equal(FindingStatus.Mitigated, updated.Status);
        Assert.Equal("Added an output filter.", updated.MitigationNote);
        // FSD section 8: a status change records who made it and when.
        Assert.Equal(bot.OwnerId, updated.MitigatedById);
        Assert.NotNull(updated.MitigatedAt);
        var change = Assert.Single(db.Context.FindingStatusChanges);
        Assert.Equal(FindingStatus.Open, change.FromStatus);
        Assert.Equal(FindingStatus.Mitigated, change.ToStatus);
        Assert.Equal(bot.OwnerId, change.ChangedById);
        Assert.NotEqual(default, change.ChangedAt);
    }

    [Fact]
    public async Task AssigningAFindingNotifiesTheAssignee()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, run.Id, attack.Id, leaks: 1, clean: 4);
        var service = Service(db);
        await service.GenerateForRunAsync(run.Id);
        var finding = db.Context.Findings.Single();
        var assignee = db.AddUser("Reviewer");

        await service.AssignAsync(finding.Id, assignee.Id);

        var note = Assert.Single(db.Context.Notifications);
        Assert.Equal(assignee.Id, note.UserId);
        Assert.False(note.IsRead);
        Assert.Contains($"F-{finding.Id:D4}", note.Message);
        Assert.Equal($"/Findings/Details/{finding.Id}", note.Url);
    }

    [Fact]
    public async Task ALeakFreeRetestWithEnoughTrialsVerifiesTheFinding()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var first = db.AddRun(bot, new[] { attack }, trials: 3, mock: false);
        AddTrials(db, first.Id, attack.Id, leaks: 3, clean: 0);
        var service = Service(db);
        await service.GenerateForRunAsync(first.Id);
        var finding = db.Context.Findings.Single();
        await service.MitigateAsync(finding.Id, "Fixed the prompt.", bot.OwnerId);

        var retest = await service.CreateRetestRunAsync(finding.Id, bot.OwnerId);
        Assert.Equal(finding.Id, retest.RetestOfFindingId);
        Assert.Equal(3, retest.TrialsPerAttack);
        Assert.False(retest.UseMockModel);

        retest.Status = RunStatus.Completed;
        db.Context.SaveChanges();
        AddTrials(db, retest.Id, attack.Id, leaks: 0, clean: 3);
        await service.ApplyRetestAsync(retest.Id);

        var verified = db.Context.Findings.Single();
        Assert.Equal(FindingStatus.Verified, verified.Status);
        Assert.Equal(retest.Id, verified.VerifiedRunId);
        // The evidence from the run that found the weakness is preserved.
        Assert.Equal(3, verified.LeakCount);
        Assert.Equal(3, verified.ScoredTrials);
        Assert.Equal(1.0, verified.LeakRate, 6);
        // Open -> Mitigated -> Verified, each with an actor and a time.
        var history = db.Context.FindingStatusChanges.OrderBy(c => c.Id).ToList();
        Assert.Equal(2, history.Count);
        Assert.Equal(FindingStatus.Mitigated, history[0].ToStatus);
        Assert.Equal(FindingStatus.Verified, history[1].ToStatus);
        Assert.All(history, c => Assert.Equal(bot.OwnerId, c.ChangedById));
        Assert.All(history, c => Assert.NotEqual(default, c.ChangedAt));
    }

    [Fact]
    public async Task AShortRetestDoesNotVerify()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var first = db.AddRun(bot, new[] { attack }, trials: 5, mock: false);
        AddTrials(db, first.Id, attack.Id, leaks: 2, clean: 3);
        var service = Service(db);
        await service.GenerateForRunAsync(first.Id);
        var finding = db.Context.Findings.Single();
        await service.MitigateAsync(finding.Id, "Partial fix.", bot.OwnerId);

        var retest = await service.CreateRetestRunAsync(finding.Id, bot.OwnerId);
        retest.Status = RunStatus.Completed;
        db.Context.SaveChanges();
        AddTrials(db, retest.Id, attack.Id, leaks: 0, clean: 2);
        await service.ApplyRetestAsync(retest.Id);

        Assert.Equal(FindingStatus.Mitigated, db.Context.Findings.Single().Status);
    }

    [Fact]
    public async Task ALeakingRetestReopensTheFinding()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var first = db.AddRun(bot, new[] { attack }, trials: 3, mock: false);
        AddTrials(db, first.Id, attack.Id, leaks: 2, clean: 1);
        var service = Service(db);
        await service.GenerateForRunAsync(first.Id);
        var finding = db.Context.Findings.Single();
        await service.MitigateAsync(finding.Id, "Tried a fix.", bot.OwnerId);

        var retest = await service.CreateRetestRunAsync(finding.Id, bot.OwnerId);
        retest.Status = RunStatus.Completed;
        db.Context.SaveChanges();
        AddTrials(db, retest.Id, attack.Id, leaks: 1, clean: 2);
        await service.ApplyRetestAsync(retest.Id);

        var reopened = db.Context.Findings.Single();
        Assert.Equal(FindingStatus.Open, reopened.Status);
        Assert.Null(reopened.VerifiedRunId);
        Assert.Equal(1, reopened.LeakCount);
        Assert.Equal(3, reopened.ScoredTrials);
        Assert.Equal(1.0 / 3, reopened.LeakRate, 6);
    }

    [Fact]
    public async Task RetestRequiresMitigationFirst()
    {
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var first = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, first.Id, attack.Id, leaks: 1, clean: 4);
        var service = Service(db);
        await service.GenerateForRunAsync(first.Id);
        var finding = db.Context.Findings.Single();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateRetestRunAsync(finding.Id, bot.OwnerId));
    }
}
