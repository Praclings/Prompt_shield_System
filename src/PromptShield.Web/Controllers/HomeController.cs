using System.Diagnostics;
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
public class HomeController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IReportService _reports;
    private readonly UserManager<ApplicationUser> _userManager;

    public HomeController(
        ApplicationDbContext db,
        IReportService reports,
        UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _reports = reports;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index(int? chatbotId, bool includeMock = false)
    {
        var userId = _userManager.GetUserId(User)!;
        var viewAll = AccessRules.CanViewAll(User);

        var botsQuery = _db.Chatbots.AsNoTracking()
            .Include(c => c.Owner)
            .Where(c => c.IsActive);
        if (!viewAll)
        {
            botsQuery = botsQuery.Where(c => c.OwnerId == userId);
        }

        var bots = await botsQuery.OrderBy(c => c.Name).ToListAsync();

        var runsQuery = _db.TestRuns.AsNoTracking().Include(r => r.Chatbot).AsQueryable();
        if (!viewAll)
        {
            runsQuery = runsQuery.Where(r => r.Chatbot!.OwnerId == userId);
        }

        // With no chatbot chosen, land on one that actually has a completed run
        // instead of whichever name sorts first.
        var lastRunChatbotId = await runsQuery
            .Where(r => r.Status == RunStatus.Completed && (includeMock || !r.UseMockModel))
            .OrderByDescending(r => r.Id)
            .Select(r => (int?)r.ChatbotId)
            .FirstOrDefaultAsync();

        var selected = chatbotId.HasValue
            ? bots.FirstOrDefault(c => c.Id == chatbotId.Value)
            : bots.FirstOrDefault(c => c.Id == lastRunChatbotId) ?? bots.FirstOrDefault();

        var recentRuns = await runsQuery
            .OrderByDescending(r => r.Id)
            .Take(8)
            .ToListAsync();

        var findingsQuery = _db.Findings.AsNoTracking();
        if (!viewAll)
        {
            findingsQuery = findingsQuery.Where(f => f.Chatbot!.OwnerId == userId);
        }

        var trialsQuery = _db.Trials.AsNoTracking();
        if (!viewAll)
        {
            trialsQuery = trialsQuery.Where(t => t.TestRun!.Chatbot!.OwnerId == userId);
        }

        var model = new DashboardViewModel
        {
            Chatbots = bots,
            SelectedChatbot = selected,
            RecentRuns = recentRuns,
            OpenFindings = await findingsQuery.CountAsync(f => f.Status != FindingStatus.Verified),
            HighFindings = await findingsQuery.CountAsync(f =>
                f.Status != FindingStatus.Verified && f.Severity == Severity.High),
            CompletedRuns = await runsQuery.CountAsync(r => r.Status == RunStatus.Completed),
            TotalTrials = await trialsQuery.CountAsync(),
            IncludeMock = includeMock,
            HasMockRunsForSelected = selected is not null && await runsQuery.AnyAsync(r =>
                r.ChatbotId == selected.Id && r.UseMockModel && r.Status == RunStatus.Completed)
        };

        if (selected is not null)
        {
            model.Trend = await _reports.BuildTrendAsync(selected.Id, includeMock);
        }

        return View(model);
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel
        {
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
        });
    }
}
