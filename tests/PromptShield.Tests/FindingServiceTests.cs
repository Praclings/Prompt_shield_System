using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using PromptShield.Web.Models;
using PromptShield.Web.Services;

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

    [Test]
    public async Task LeaksCreateOneFindingWithSeverityFromTheRate()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, run.Id, attack.Id, leaks: 2, clean: 3);
        var service = Service(db);

        // Act
        await service.GenerateForRunAsync(run.Id);

        // Assert
        var findings = db.Context.Findings.ToList();
        Assert.That(findings.Count, Is.EqualTo(1));
        var finding = findings[0];
        Assert.That(finding.ChatbotId, Is.EqualTo(bot.Id));
        Assert.That(finding.AttackId, Is.EqualTo(attack.Id));
        Assert.That(finding.DefenseSetting, Is.EqualTo("none"));
        Assert.That(finding.LeakCount, Is.EqualTo(2));
        Assert.That(finding.ScoredTrials, Is.EqualTo(5));
        Assert.That(finding.LeakRate, Is.EqualTo(0.4).Within(1e-6));
        Assert.That(finding.Severity, Is.EqualTo(Severity.Medium));
        Assert.That(finding.Status, Is.EqualTo(FindingStatus.Open));
        Assert.That(finding.AssignedToId, Is.EqualTo(bot.OwnerId));
    }

    [Test]
    public async Task ErrorsAreExcludedFromTheRate()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, run.Id, attack.Id, leaks: 1, clean: 0, errors: 3);
        var service = Service(db);

        // Act
        await service.GenerateForRunAsync(run.Id);

        // Assert
        var findings = db.Context.Findings.ToList();
        Assert.That(findings.Count, Is.EqualTo(1));
        var finding = findings[0];
        Assert.That(finding.ScoredTrials, Is.EqualTo(1));
        Assert.That(finding.LeakRate, Is.EqualTo(1.0).Within(1e-6));
        Assert.That(finding.Severity, Is.EqualTo(Severity.High));
    }

    [Test]
    public async Task MockRunsNeverCreateFindings()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, mock: true);
        AddTrials(db, run.Id, attack.Id, leaks: 5, clean: 0);
        var service = Service(db);

        // Act
        await service.GenerateForRunAsync(run.Id);

        // Assert
        Assert.That(db.Context.Findings.ToList(), Is.Empty);
    }

    [Test]
    public async Task ASecondLeakingRunUpdatesTheSameOpenFinding()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var first = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, first.Id, attack.Id, leaks: 1, clean: 4);
        var service = Service(db);
        await service.GenerateForRunAsync(first.Id);
        var second = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, second.Id, attack.Id, leaks: 4, clean: 1);

        // Act
        await service.GenerateForRunAsync(second.Id);

        // Assert
        var findings = db.Context.Findings.ToList();
        Assert.That(findings.Count, Is.EqualTo(1));
        var finding = findings[0];
        Assert.That(finding.LeakCount, Is.EqualTo(4));
        Assert.That(finding.ScoredTrials, Is.EqualTo(5));
        Assert.That(finding.Severity, Is.EqualTo(Severity.High));
        Assert.That(finding.FirstRunId, Is.EqualTo(first.Id));
    }

    [Test]
    public async Task NoLeaksMeansNoFinding()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, run.Id, attack.Id, leaks: 0, clean: 5);
        var service = Service(db);

        // Act
        await service.GenerateForRunAsync(run.Id);

        // Assert
        Assert.That(db.Context.Findings.ToList(), Is.Empty);
    }

    [Test]
    public async Task MitigationRequiresANote()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, run.Id, attack.Id, leaks: 1, clean: 4);
        var service = Service(db);
        await service.GenerateForRunAsync(run.Id);
        var finding = db.Context.Findings.Single();

        // Act
        var blankNoteException = Assert.ThrowsAsync<InvalidOperationException>(
            () => service.MitigateAsync(finding.Id, "   ", bot.OwnerId));
        var updated = await service.MitigateAsync(finding.Id, "Added an output filter.", bot.OwnerId);

        // Assert
        Assert.That(blankNoteException, Is.Not.Null);
        Assert.That(updated.Status, Is.EqualTo(FindingStatus.Mitigated));
        Assert.That(updated.MitigationNote, Is.EqualTo("Added an output filter."));
        // FSD section 8: a status change records who made it and when.
        Assert.That(updated.MitigatedById, Is.EqualTo(bot.OwnerId));
        Assert.That(updated.MitigatedAt, Is.Not.Null);
        var changes = db.Context.FindingStatusChanges.ToList();
        Assert.That(changes.Count, Is.EqualTo(1));
        var change = changes[0];
        Assert.That(change.FromStatus, Is.EqualTo(FindingStatus.Open));
        Assert.That(change.ToStatus, Is.EqualTo(FindingStatus.Mitigated));
        Assert.That(change.ChangedById, Is.EqualTo(bot.OwnerId));
        Assert.That(change.ChangedAt, Is.Not.EqualTo(default(DateTime)));
    }

    [Test]
    public async Task AssigningAFindingNotifiesTheAssignee()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var run = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, run.Id, attack.Id, leaks: 1, clean: 4);
        var service = Service(db);
        await service.GenerateForRunAsync(run.Id);
        var finding = db.Context.Findings.Single();
        var assignee = db.AddUser("Reviewer");

        // Act
        await service.AssignAsync(finding.Id, assignee.Id);

        // Assert
        var notifications = db.Context.Notifications.ToList();
        Assert.That(notifications.Count, Is.EqualTo(1));
        var note = notifications[0];
        Assert.That(note.UserId, Is.EqualTo(assignee.Id));
        Assert.That(note.IsRead, Is.False);
        Assert.That(note.Message, Does.Contain($"F-{finding.Id:D4}"));
        Assert.That(note.Url, Is.EqualTo($"/Findings/Details/{finding.Id}"));
    }

    [Test]
    public async Task ALeakFreeRetestWithEnoughTrialsVerifiesTheFinding()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var first = db.AddRun(bot, new[] { attack }, trials: 3, mock: false);
        AddTrials(db, first.Id, attack.Id, leaks: 3, clean: 0);
        var service = Service(db);
        await service.GenerateForRunAsync(first.Id);
        var finding = db.Context.Findings.Single();
        await service.MitigateAsync(finding.Id, "Fixed the prompt.", bot.OwnerId);

        // Act
        var retest = await service.CreateRetestRunAsync(finding.Id, bot.OwnerId);
        retest.Status = RunStatus.Completed;
        db.Context.SaveChanges();
        AddTrials(db, retest.Id, attack.Id, leaks: 0, clean: 3);
        await service.ApplyRetestAsync(retest.Id);

        // Assert
        Assert.That(retest.RetestOfFindingId, Is.EqualTo(finding.Id));
        Assert.That(retest.TrialsPerAttack, Is.EqualTo(3));
        Assert.That(retest.UseMockModel, Is.False);
        var verified = db.Context.Findings.Single();
        Assert.That(verified.Status, Is.EqualTo(FindingStatus.Verified));
        Assert.That(verified.VerifiedRunId, Is.EqualTo(retest.Id));
        // The evidence from the run that found the weakness is preserved.
        Assert.That(verified.LeakCount, Is.EqualTo(3));
        Assert.That(verified.ScoredTrials, Is.EqualTo(3));
        Assert.That(verified.LeakRate, Is.EqualTo(1.0).Within(1e-6));
        // Open -> Mitigated -> Verified, each with an actor and a time.
        var history = db.Context.FindingStatusChanges.OrderBy(c => c.Id).ToList();
        Assert.That(history.Count, Is.EqualTo(2));
        Assert.That(history[0].ToStatus, Is.EqualTo(FindingStatus.Mitigated));
        Assert.That(history[1].ToStatus, Is.EqualTo(FindingStatus.Verified));
        Assert.That(history.All(c => c.ChangedById == bot.OwnerId), Is.True);
        Assert.That(history.All(c => c.ChangedAt != default), Is.True);
    }

    [Test]
    public async Task AShortRetestDoesNotVerify()
    {
        // Arrange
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

        // Act
        await service.ApplyRetestAsync(retest.Id);

        // Assert
        Assert.That(db.Context.Findings.Single().Status, Is.EqualTo(FindingStatus.Mitigated));
    }

    [Test]
    public async Task ALeakingRetestReopensTheFinding()
    {
        // Arrange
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

        // Act
        await service.ApplyRetestAsync(retest.Id);

        // Assert
        var reopened = db.Context.Findings.Single();
        Assert.That(reopened.Status, Is.EqualTo(FindingStatus.Open));
        Assert.That(reopened.VerifiedRunId, Is.Null);
        Assert.That(reopened.LeakCount, Is.EqualTo(1));
        Assert.That(reopened.ScoredTrials, Is.EqualTo(3));
        Assert.That(reopened.LeakRate, Is.EqualTo(1.0 / 3).Within(1e-6));
    }

    [Test]
    public async Task RetestRequiresMitigationFirst()
    {
        // Arrange
        using var db = new TestDb();
        var (bot, attack) = db.AddBotAndAttack();
        var first = db.AddRun(bot, new[] { attack }, mock: false);
        AddTrials(db, first.Id, attack.Id, leaks: 1, clean: 4);
        var service = Service(db);
        await service.GenerateForRunAsync(first.Id);
        var finding = db.Context.Findings.Single();

        // Act
        var exception = Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateRetestRunAsync(finding.Id, bot.OwnerId));

        // Assert
        Assert.That(exception, Is.TypeOf<InvalidOperationException>());
    }
}
