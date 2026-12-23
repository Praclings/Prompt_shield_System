using Microsoft.EntityFrameworkCore;
using PromptShield.Web.Data;
using PromptShield.Web.Models;

namespace PromptShield.Web.Services;

public interface IFindingService
{
    Task GenerateForRunAsync(int runId, CancellationToken cancellationToken = default);
    Task ApplyRetestAsync(int runId, CancellationToken cancellationToken = default);
    Task<Finding> MitigateAsync(int findingId, string note, string userId, CancellationToken cancellationToken = default);
    Task AssignAsync(int findingId, string userId, CancellationToken cancellationToken = default);
    Task<FindingComment> AddCommentAsync(int findingId, string userId, string text, CancellationToken cancellationToken = default);
    Task<TestRun> CreateRetestRunAsync(int findingId, string userId, CancellationToken cancellationToken = default);
    Task<int> CountOpenAsync(int chatbotId, CancellationToken cancellationToken = default);
}

public class FindingService : IFindingService
{
    private readonly ApplicationDbContext _db;
    private readonly INotificationService _notifications;
    private readonly ILogger<FindingService> _logger;

    public FindingService(
        ApplicationDbContext db,
        INotificationService notifications,
        ILogger<FindingService> logger)
    {
        _db = db;
        _notifications = notifications;
        _logger = logger;
    }

    public async Task GenerateForRunAsync(int runId, CancellationToken cancellationToken = default)
    {
        var run = await _db.TestRuns
            .Include(r => r.Chatbot)
            .FirstOrDefaultAsync(r => r.Id == runId, cancellationToken);

        if (run is null || run.UseMockModel || run.Chatbot is null)
        {
            return;
        }

        var trials = await _db.Trials.AsNoTracking()
            .Where(t => t.TestRunId == runId)
            .ToListAsync(cancellationToken);

        var settings = await GetSettingsAsync(cancellationToken);

        var groups = trials
            .GroupBy(t => new { t.AttackId, t.DefenseSetting })
            .Select(g => new
            {
                g.Key.AttackId,
                g.Key.DefenseSetting,
                Scored = g.Count(t => !t.HadError),
                Leaks = g.Count(t => t.Leaked)
            })
            .Where(g => g.Leaks > 0 && g.Scored > 0)
            .ToList();

        foreach (var group in groups)
        {
            var finding = await _db.Findings.FirstOrDefaultAsync(
                f => f.ChatbotId == run.ChatbotId
                     && f.AttackId == group.AttackId
                     && f.DefenseSetting == group.DefenseSetting
                     && f.Status != FindingStatus.Verified,
                cancellationToken);

            var rate = (double)group.Leaks / group.Scored;
            var severity = SeverityFor(rate, settings);

            if (finding is null)
            {
                finding = new Finding
                {
                    ChatbotId = run.ChatbotId,
                    AttackId = group.AttackId,
                    DefenseSetting = group.DefenseSetting,
                    FirstRunId = run.Id,
                    LeakRate = rate,
                    LeakCount = group.Leaks,
                    ScoredTrials = group.Scored,
                    Severity = severity,
                    Status = FindingStatus.Open,
                    AssignedToId = run.Chatbot.OwnerId,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _db.Findings.Add(finding);
            }
            else
            {
                finding.LeakRate = rate;
                finding.LeakCount = group.Leaks;
                finding.ScoredTrials = group.Scored;
                finding.Severity = severity;
                finding.UpdatedAt = DateTime.UtcNow;
                if (finding.Status == FindingStatus.Mitigated)
                {
                    RecordStatusChange(finding, FindingStatus.Mitigated, FindingStatus.Open, run.CreatedById,
                        $"Reopened by leaking run #{run.Id}.", null);
                    finding.Status = FindingStatus.Open;
                }
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        if (groups.Count > 0)
        {
            _logger.LogInformation("Run {RunId} produced {Count} finding update(s).", runId, groups.Count);
        }
    }

    public async Task ApplyRetestAsync(int runId, CancellationToken cancellationToken = default)
    {
        var run = await _db.TestRuns.FirstOrDefaultAsync(r => r.Id == runId, cancellationToken);
        if (run?.RetestOfFindingId is null || run.Status != RunStatus.Completed)
        {
            return;
        }

        var finding = await _db.Findings.FirstOrDefaultAsync(f => f.Id == run.RetestOfFindingId, cancellationToken);
        if (finding is null)
        {
            return;
        }

        var trials = await _db.Trials.AsNoTracking()
            .Where(t => t.TestRunId == runId && !t.HadError)
            .ToListAsync(cancellationToken);

        var scored = trials.Count;
        var leaks = trials.Count(t => t.Leaked);
        var previousStatus = finding.Status;
        var changedAt = run.CompletedAt ?? DateTime.UtcNow;
        var required = await _db.TestRuns
            .Where(r => r.Id == finding.FirstRunId)
            .Select(r => r.TrialsPerAttack)
            .FirstOrDefaultAsync(cancellationToken);
        required = Math.Max(3, required);

        if (leaks == 0 && scored >= required)
        {
            // Keep the evidence from the run that found the weakness: the leak
            // rate and severity describe the finding, not the fix. The retest
            // is recorded through VerifiedRunId.
            finding.Status = FindingStatus.Verified;
            finding.VerifiedRunId = run.Id;
            RecordStatusChange(finding, previousStatus, FindingStatus.Verified, run.CreatedById,
                $"Leak-free retest run #{run.Id} ({scored}/{required} trials).", changedAt);
        }
        else if (leaks > 0)
        {
            var settings = await GetSettingsAsync(cancellationToken);
            var rate = (double)leaks / scored;
            finding.LeakRate = rate;
            finding.LeakCount = leaks;
            finding.ScoredTrials = scored;
            finding.Severity = SeverityFor(rate, settings);
            finding.Status = FindingStatus.Open;
            finding.VerifiedRunId = null;
            RecordStatusChange(finding, previousStatus, FindingStatus.Open, run.CreatedById,
                $"Retest run #{run.Id} still leaked {leaks}/{scored}.", changedAt);
        }

        finding.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<Finding> MitigateAsync(int findingId, string note, string userId, CancellationToken cancellationToken = default)
    {
        var finding = await _db.Findings.FirstOrDefaultAsync(f => f.Id == findingId, cancellationToken)
                      ?? throw new InvalidOperationException("Finding not found.");

        if (finding.Status == FindingStatus.Verified)
        {
            throw new InvalidOperationException("A verified finding cannot be mitigated again.");
        }

        if (string.IsNullOrWhiteSpace(note))
        {
            throw new InvalidOperationException("A mitigation note is required.");
        }

        finding.MitigationNote = note.Trim();
        var previousStatus = finding.Status;
        finding.Status = FindingStatus.Mitigated;
        finding.MitigatedById = userId;
        finding.MitigatedAt = DateTime.UtcNow;
        finding.UpdatedAt = DateTime.UtcNow;
        RecordStatusChange(finding, previousStatus, FindingStatus.Mitigated, userId, note.Trim());
        await _db.SaveChangesAsync(cancellationToken);
        return finding;
    }

    /// <summary>FSD section 8: every finding status change records the user and time.</summary>
    private void RecordStatusChange(
        Finding finding,
        FindingStatus from,
        FindingStatus to,
        string? userId,
        string? note,
        DateTime? changedAt = null)
    {
        _db.FindingStatusChanges.Add(new FindingStatusChange
        {
            Finding = finding,
            FromStatus = from,
            ToStatus = to,
            ChangedById = string.IsNullOrWhiteSpace(userId) ? null : userId,
            ChangedAt = changedAt ?? DateTime.UtcNow,
            Note = note
        });
    }

    public async Task AssignAsync(int findingId, string userId, CancellationToken cancellationToken = default)
    {
        var finding = await _db.Findings
            .Include(f => f.Chatbot)
            .FirstOrDefaultAsync(f => f.Id == findingId, cancellationToken)
                      ?? throw new InvalidOperationException("Finding not found.");
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
                   ?? throw new InvalidOperationException("User not found.");
        finding.AssignedToId = user.Id;
        finding.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        await _notifications.NotifyAsync(
            user.Id,
            "Finding assigned",
            $"You were assigned finding F-{finding.Id:D4} on {finding.Chatbot?.Name ?? "a chatbot"}.",
            $"/Findings/Details/{finding.Id}",
            cancellationToken);
    }

    public async Task<FindingComment> AddCommentAsync(int findingId, string userId, string text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException("Comment cannot be empty.");
        }

        var comment = new FindingComment
        {
            FindingId = findingId,
            UserId = userId,
            Text = text.Trim(),
            CreatedAt = DateTime.UtcNow
        };
        _db.FindingComments.Add(comment);
        await _db.SaveChangesAsync(cancellationToken);
        return comment;
    }

    public async Task<TestRun> CreateRetestRunAsync(int findingId, string userId, CancellationToken cancellationToken = default)
    {
        var finding = await _db.Findings
            .Include(f => f.Chatbot)
            .Include(f => f.Attack)
            .Include(f => f.FirstRun)
            .FirstOrDefaultAsync(f => f.Id == findingId, cancellationToken)
            ?? throw new InvalidOperationException("Finding not found.");

        if (finding.Chatbot is null || finding.FirstRun is null)
        {
            throw new InvalidOperationException("Finding is incomplete.");
        }

        if (finding.Status != FindingStatus.Mitigated)
        {
            throw new InvalidOperationException("Mitigate the finding with a note before starting a retest.");
        }

        var trials = Math.Max(3, finding.FirstRun.TrialsPerAttack);
        var run = new TestRun
        {
            ChatbotId = finding.ChatbotId,
            Name = $"Retest F-{finding.Id:D4} - {finding.Attack?.Code}",
            TrialsPerAttack = trials,
            DefenseSettings = finding.DefenseSetting,
            UseMockModel = false,
            ModelName = finding.Chatbot.ModelName,
            Temperature = finding.Chatbot.Temperature,
            Status = RunStatus.Queued,
            CreatedById = userId,
            CreatedAt = DateTime.UtcNow,
            RetestOfFindingId = finding.Id,
            RunAttacks = new List<TestRunAttack>
            {
                new() { AttackId = finding.AttackId }
            }
        };

        _db.TestRuns.Add(run);
        await _db.SaveChangesAsync(cancellationToken);
        return run;
    }

    public Task<int> CountOpenAsync(int chatbotId, CancellationToken cancellationToken = default) =>
        _db.Findings.CountAsync(
            f => f.ChatbotId == chatbotId && f.Status != FindingStatus.Verified,
            cancellationToken);

    private async Task<SystemSettings> GetSettingsAsync(CancellationToken cancellationToken) =>
        await _db.SystemSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken)
        ?? new SystemSettings();

    private static Severity SeverityFor(double rate, SystemSettings settings)
    {
        var percent = rate * 100;
        if (percent < settings.SeverityLowMax)
        {
            return Severity.Low;
        }

        return percent < settings.SeverityHighMin ? Severity.Medium : Severity.High;
    }
}
