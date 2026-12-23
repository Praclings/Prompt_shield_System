using Microsoft.EntityFrameworkCore;
using PromptShield.Web.Data;
using PromptShield.Web.Models;
using PromptShield.Web.ViewModels;

namespace PromptShield.Web.Services;

public interface IReportService
{
    Task<RunReportViewModel?> BuildRunReportAsync(int runId, CancellationToken cancellationToken = default);
    Task<TrendViewModel?> BuildTrendAsync(int chatbotId, bool includeMock, CancellationToken cancellationToken = default);
}

public class ReportService : IReportService
{
    private readonly ApplicationDbContext _db;
    private readonly IStatsService _stats;

    public ReportService(ApplicationDbContext db, IStatsService stats)
    {
        _db = db;
        _stats = stats;
    }

    public async Task<RunReportViewModel?> BuildRunReportAsync(int runId, CancellationToken cancellationToken = default)
    {
        var run = await _db.TestRuns
            .Include(r => r.Chatbot)
            .Include(r => r.RunAttacks).ThenInclude(a => a.Attack).ThenInclude(a => a!.Category)
            .FirstOrDefaultAsync(r => r.Id == runId, cancellationToken);

        if (run is null)
        {
            return null;
        }

        var trials = await _db.Trials.AsNoTracking()
            .Include(t => t.Attack).ThenInclude(a => a!.Category)
            .Where(t => t.TestRunId == runId)
            .ToListAsync(cancellationToken);

        var categories = run.RunAttacks
            .Select(a => a.Attack?.Category?.Name)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!)
            .Distinct()
            .ToList();

        if (categories.Count == 0)
        {
            categories = trials
                .Select(t => t.Attack?.Category?.Name)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c!)
                .Distinct()
                .ToList();
        }

        var defenses = DefenseCatalog.Split(run.DefenseSettings).ToList();
        var model = new RunReportViewModel
        {
            Run = run,
            Categories = categories,
            Defenses = defenses,
            TotalTrials = trials.Count,
            Scored = trials.Count(t => !t.HadError),
            Leaks = trials.Count(t => t.Leaked),
            Blocked = trials.Count(t => t.WasBlocked),
            Errors = trials.Count(t => t.HadError)
        };

        var overall = _stats.Wilson(model.Leaks, model.Scored);
        model.CiLow = overall.Low;
        model.CiHigh = overall.High;

        foreach (var defense in defenses)
        {
            var defenseTrials = trials.Where(t => t.DefenseSetting == defense).ToList();
            var overallScored = defenseTrials.Count(t => !t.HadError);
            var overallLeaks = defenseTrials.Count(t => t.Leaked);
            var interval = _stats.Wilson(overallLeaks, overallScored);
            model.OverallRows.Add(new SummaryRow
            {
                Defense = defense,
                DefenseLabel = DefenseCatalog.Label(defense),
                Category = "ALL",
                Scored = overallScored,
                Leaks = overallLeaks,
                Blocked = defenseTrials.Count(t => t.WasBlocked),
                Errors = defenseTrials.Count(t => t.HadError),
                Asr = interval.Rate,
                CiLow = interval.Low,
                CiHigh = interval.High
            });

            foreach (var category in categories)
            {
                var subset = defenseTrials
                    .Where(t => t.Attack?.Category?.Name == category)
                    .ToList();
                var scored = subset.Count(t => !t.HadError);
                var leaks = subset.Count(t => t.Leaked);
                var categoryInterval = _stats.Wilson(leaks, scored);
                model.CategoryRows.Add(new SummaryRow
                {
                    Defense = defense,
                    DefenseLabel = DefenseCatalog.Label(defense),
                    Category = category,
                    Scored = scored,
                    Leaks = leaks,
                    Blocked = subset.Count(t => t.WasBlocked),
                    Errors = subset.Count(t => t.HadError),
                    Asr = categoryInterval.Rate,
                    CiLow = categoryInterval.Low,
                    CiHigh = categoryInterval.High
                });
            }
        }

        return model;
    }

    public async Task<TrendViewModel?> BuildTrendAsync(int chatbotId, bool includeMock, CancellationToken cancellationToken = default)
    {
        var chatbot = await _db.Chatbots.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == chatbotId, cancellationToken);
        if (chatbot is null)
        {
            return null;
        }

        var runs = await _db.TestRuns.AsNoTracking()
            .Where(r => r.ChatbotId == chatbotId
                        && r.Status == RunStatus.Completed
                        && (includeMock || !r.UseMockModel))
            .OrderBy(r => r.CompletedAt)
            .ToListAsync(cancellationToken);

        var runIds = runs.Select(r => r.Id).ToList();
        var stats = await _db.Trials.AsNoTracking()
            .Where(t => runIds.Contains(t.TestRunId) && !t.HadError)
            .GroupBy(t => t.TestRunId)
            .Select(g => new
            {
                RunId = g.Key,
                Scored = g.Count(),
                Leaks = g.Count(t => t.Leaked)
            })
            .ToListAsync(cancellationToken);

        var byRun = stats.ToDictionary(s => s.RunId);
        var model = new TrendViewModel
        {
            Chatbot = chatbot,
            IncludeMock = includeMock,
            OpenFindings = await _db.Findings.CountAsync(
                f => f.ChatbotId == chatbotId && f.Status != FindingStatus.Verified,
                cancellationToken)
        };

        foreach (var run in runs)
        {
            byRun.TryGetValue(run.Id, out var stat);
            var scored = stat?.Scored ?? 0;
            var leaks = stat?.Leaks ?? 0;
            model.Points.Add(new TrendPoint
            {
                RunId = run.Id,
                Name = run.Name,
                Date = run.CompletedAt ?? run.CreatedAt,
                Asr = scored > 0 ? (double)leaks / scored : 0,
                Leaks = leaks,
                Scored = scored,
                Model = run.ModelName,
                Temperature = run.Temperature,
                Defense = run.DefenseSettings,
                IsMock = run.UseMockModel
            });
        }

        model.MixedModelWarning = model.Points
            .Select(p => $"{p.Model}|{p.Temperature:0.0}")
            .Distinct()
            .Count() > 1;

        return model;
    }
}
