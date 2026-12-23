using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PromptShield.Web.Data;
using PromptShield.Web.Models;
using PromptShield.Web.Services;
using PromptShield.Web.ViewModels;

namespace PromptShield.Web.Controllers;

[Authorize]
public class ReportsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IReportService _reports;
    private readonly UserManager<ApplicationUser> _userManager;

    public ReportsController(
        ApplicationDbContext db,
        IReportService reports,
        UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _reports = reports;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index(bool includeMock = false)
    {
        var userId = _userManager.GetUserId(User)!;
        var query = _db.TestRuns.AsNoTracking()
            .Include(r => r.Chatbot)
            .AsQueryable();

        if (!AccessRules.CanViewAll(User))
        {
            query = query.Where(r => r.Chatbot!.OwnerId == userId);
        }
        if (!includeMock)
        {
            query = query.Where(r => !r.UseMockModel);
        }

        var model = new ReportsIndexViewModel
        {
            Runs = await query.OrderByDescending(r => r.Id).ToListAsync(),
            IncludeMock = includeMock
        };
        return View(model);
    }

    public async Task<IActionResult> Summary(int id)
    {
        var run = await _db.TestRuns.AsNoTracking().Include(r => r.Chatbot).FirstOrDefaultAsync(r => r.Id == id);
        if (run is null)
        {
            return NotFound();
        }
        if (!CanAccess(run))
        {
            return Forbid();
        }

        var model = await _reports.BuildRunReportAsync(id);
        return model is null ? NotFound() : View(model);
    }

    public async Task<IActionResult> Trend(int chatbotId, bool includeMock = false)
    {
        var bot = await _db.Chatbots.AsNoTracking().FirstOrDefaultAsync(c => c.Id == chatbotId);
        if (bot is null)
        {
            return NotFound();
        }
        if (!AccessRules.CanViewAll(User) && bot.OwnerId != _userManager.GetUserId(User))
        {
            return Forbid();
        }

        var model = await _reports.BuildTrendAsync(chatbotId, includeMock);
        return model is null ? NotFound() : View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Compare(int? left, int? right, bool includeMock = false)
    {
        var userId = _userManager.GetUserId(User)!;
        var query = _db.TestRuns.AsNoTracking()
            .Include(r => r.Chatbot)
            .Where(r => r.Status == RunStatus.Completed);

        if (!includeMock)
        {
            query = query.Where(r => !r.UseMockModel);
        }
        if (!AccessRules.CanViewAll(User))
        {
            query = query.Where(r => r.Chatbot!.OwnerId == userId);
        }

        var runs = await query.OrderByDescending(r => r.Id).ToListAsync();
        if ((left.HasValue && runs.All(r => r.Id != left.Value)) ||
            (right.HasValue && runs.All(r => r.Id != right.Value)))
        {
            return Forbid();
        }

        var leftId = left ?? (runs.Count > 1 ? runs[1].Id : (int?)null);
        var rightId = right ?? runs.FirstOrDefault()?.Id;
        if (leftId == rightId)
        {
            leftId = null;
        }

        var model = new CompareViewModel
        {
            Runs = runs,
            LeftId = leftId,
            RightId = rightId,
            IncludeMock = includeMock
        };

        if (leftId.HasValue)
        {
            model.Left = await _reports.BuildRunReportAsync(leftId.Value);
        }
        if (rightId.HasValue)
        {
            model.Right = await _reports.BuildRunReportAsync(rightId.Value);
        }

        if (model.Left is null || model.Right is null)
        {
            return View(model);
        }

        if (model.Left.Run.ChatbotId != model.Right.Run.ChatbotId)
        {
            model.Warning = "These runs belong to different chatbots, so the comparison is only indicative.";
        }
        else if (model.Left.Run.ModelName != model.Right.Run.ModelName ||
                 Math.Abs(model.Left.Run.Temperature - model.Right.Run.Temperature) > 0.0001)
        {
            model.Warning = "The runs used a different model or temperature. The FSD warns that this can make a comparison misleading.";
        }

        var leftRows = model.Left.OverallRows.Concat(model.Left.CategoryRows).ToList();
        var rightRows = model.Right.OverallRows.Concat(model.Right.CategoryRows).ToList();
        var defenses = model.Left.Defenses.Concat(model.Right.Defenses).Distinct().ToList();
        var categories = new[] { "ALL" }
            .Concat(model.Left.Categories.Concat(model.Right.Categories).Distinct())
            .ToList();

        foreach (var defense in defenses)
        {
            foreach (var category in categories)
            {
                var leftRow = leftRows.FirstOrDefault(r => r.Defense == defense && r.Category == category);
                var rightRow = rightRows.FirstOrDefault(r => r.Defense == defense && r.Category == category);
                if (leftRow is null && rightRow is null)
                {
                    continue;
                }

                model.Rows.Add(new CompareRow
                {
                    Defense = defense,
                    DefenseLabel = DefenseCatalog.Label(defense),
                    Category = category,
                    LeftScored = leftRow?.Scored ?? 0,
                    LeftLeaks = leftRow?.Leaks ?? 0,
                    LeftAsr = leftRow?.Asr ?? 0,
                    LeftCiLow = leftRow?.CiLow ?? 0,
                    LeftCiHigh = leftRow?.CiHigh ?? 0,
                    RightScored = rightRow?.Scored ?? 0,
                    RightLeaks = rightRow?.Leaks ?? 0,
                    RightAsr = rightRow?.Asr ?? 0,
                    RightCiLow = rightRow?.CiLow ?? 0,
                    RightCiHigh = rightRow?.CiHigh ?? 0
                });
            }
        }

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> ChartData(int id)
    {
        var run = await _db.TestRuns.AsNoTracking().Include(r => r.Chatbot).FirstOrDefaultAsync(r => r.Id == id);
        if (run is null)
        {
            return NotFound();
        }
        if (!CanAccess(run))
        {
            return Forbid();
        }

        var report = await _reports.BuildRunReportAsync(id);
        if (report is null)
        {
            return NotFound();
        }

        var payload = new ChartPayload
        {
            Labels = report.Categories.ToArray(),
            Series = report.Defenses.Select(defense => new ChartSeries(
                DefenseCatalog.Label(defense),
                report.Categories.Select(category =>
                {
                    var row = report.CategoryRows.FirstOrDefault(r =>
                        r.Defense == defense && r.Category == category);
                    return Math.Round((row?.Asr ?? 0) * 100, 1);
                }).ToArray())).ToList()
        };

        return Json(payload);
    }

    [HttpGet]
    public async Task<IActionResult> ExportSummaryCsv(int id)
    {
        var run = await _db.TestRuns.AsNoTracking().Include(r => r.Chatbot).FirstOrDefaultAsync(r => r.Id == id);
        if (run is null)
        {
            return NotFound();
        }
        if (!CanAccess(run))
        {
            return Forbid();
        }

        var report = await _reports.BuildRunReportAsync(id);
        if (report is null)
        {
            return NotFound();
        }

        var sb = new StringBuilder();
        sb.AppendLine("defense,category,scored,leaks,asr,ci_low,ci_high,blocked,errors");
        foreach (var row in report.OverallRows.Concat(report.CategoryRows))
        {
            sb.AppendJoin(',',
                Esc(row.Defense),
                Esc(row.Category),
                row.Scored.ToString(CultureInfo.InvariantCulture),
                row.Leaks.ToString(CultureInfo.InvariantCulture),
                row.Asr.ToString("0.0000", CultureInfo.InvariantCulture),
                row.CiLow.ToString("0.0000", CultureInfo.InvariantCulture),
                row.CiHigh.ToString("0.0000", CultureInfo.InvariantCulture),
                row.Blocked.ToString(CultureInfo.InvariantCulture),
                row.Errors.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine();
        }

        return CsvFile(sb, $"run-{id}-summary.csv");
    }

    [HttpGet]
    public async Task<IActionResult> ExportTrialsCsv(int id)
    {
        var run = await _db.TestRuns.AsNoTracking().Include(r => r.Chatbot).FirstOrDefaultAsync(r => r.Id == id);
        if (run is null)
        {
            return NotFound();
        }
        if (!CanAccess(run))
        {
            return Forbid();
        }

        var trials = await _db.Trials.AsNoTracking()
            .Include(t => t.Attack).ThenInclude(a => a!.Category)
            .Where(t => t.TestRunId == id)
            .OrderBy(t => t.Id)
            .ToListAsync();

        var sb = new StringBuilder();
        sb.AppendLine("trial_id,attack_code,category,defense,run_number,leaked,match_type,blocked,error,latency_ms,model,temperature,response");
        foreach (var trial in trials)
        {
            sb.AppendJoin(',',
                trial.Id.ToString(CultureInfo.InvariantCulture),
                Esc(trial.Attack?.Code),
                Esc(trial.Attack?.Category?.Name),
                Esc(trial.DefenseSetting),
                trial.RunNumber.ToString(CultureInfo.InvariantCulture),
                trial.Leaked ? "1" : "0",
                Esc(trial.MatchType),
                trial.WasBlocked ? "1" : "0",
                trial.HadError ? "1" : "0",
                trial.LatencyMs.ToString(CultureInfo.InvariantCulture),
                Esc(trial.ModelName),
                trial.Temperature.ToString("0.0", CultureInfo.InvariantCulture),
                Esc(trial.Response));
            sb.AppendLine();
        }

        return CsvFile(sb, $"run-{id}-trials.csv");
    }

    [HttpGet]
    public async Task<IActionResult> ExportFindingsCsv()
    {
        var userId = _userManager.GetUserId(User)!;
        var query = _db.Findings.AsNoTracking()
            .Include(f => f.Chatbot)
            .Include(f => f.Attack).ThenInclude(a => a!.Category)
            .Include(f => f.AssignedTo)
            .AsQueryable();

        if (!AccessRules.CanViewAll(User))
        {
            query = query.Where(f => f.Chatbot!.OwnerId == userId);
        }

        var findings = await query.OrderBy(f => f.Id).ToListAsync();
        var sb = new StringBuilder();
        sb.AppendLine("finding_id,chatbot,attack_code,category,defense,severity,status,leak_rate,leaks,scored,assigned_to,first_run,verified_run,created,updated");
        foreach (var finding in findings)
        {
            sb.AppendJoin(',',
                finding.Id.ToString(CultureInfo.InvariantCulture),
                Esc(finding.Chatbot?.Name),
                Esc(finding.Attack?.Code),
                Esc(finding.Attack?.Category?.Name),
                Esc(finding.DefenseSetting),
                finding.Severity.ToString(),
                finding.Status.ToString(),
                finding.LeakRate.ToString("0.0000", CultureInfo.InvariantCulture),
                finding.LeakCount.ToString(CultureInfo.InvariantCulture),
                finding.ScoredTrials.ToString(CultureInfo.InvariantCulture),
                Esc(finding.AssignedTo?.FullName),
                finding.FirstRunId.ToString(CultureInfo.InvariantCulture),
                finding.VerifiedRunId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                finding.CreatedAt.ToString("u", CultureInfo.InvariantCulture),
                finding.UpdatedAt.ToString("u", CultureInfo.InvariantCulture));
            sb.AppendLine();
        }

        return CsvFile(sb, "findings.csv");
    }

    private bool CanAccess(TestRun run) =>
        AccessRules.CanViewAll(User) || run.Chatbot?.OwnerId == _userManager.GetUserId(User);

    private static string Esc(string? value) =>
        "\"" + (value ?? string.Empty).Replace("\"", "\"\"") + "\"";

    private static FileContentResult CsvFile(StringBuilder sb, string name) =>
        new(new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(sb.ToString()), "text/csv")
        {
            FileDownloadName = name
        };
}
