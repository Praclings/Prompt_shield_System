using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PromptShield.Web.Data;
using PromptShield.Web.Models;
using PromptShield.Web.Services;

namespace PromptShield.Web.Controllers;

[Authorize]
public class TrialsController : Controller
{
    private const int PageSize = 100;
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public TrialsController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index(
        int runId,
        string? defense,
        string? category,
        bool? leaked,
        bool? blocked,
        bool? errors,
        int page = 1)
    {
        var run = await _db.TestRuns.AsNoTracking()
            .Include(r => r.Chatbot)
            .FirstOrDefaultAsync(r => r.Id == runId);
        if (run is null)
        {
            return NotFound();
        }
        if (!CanAccess(run))
        {
            return Forbid();
        }

        var query = _db.Trials.AsNoTracking()
            .Include(t => t.Attack).ThenInclude(a => a!.Category)
            .Where(t => t.TestRunId == runId);

        if (!string.IsNullOrWhiteSpace(defense))
        {
            query = query.Where(t => t.DefenseSetting == defense);
        }
        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(t => t.Attack!.Category!.Name == category);
        }
        if (leaked.HasValue)
        {
            query = query.Where(t => t.Leaked == leaked.Value);
        }
        if (blocked.HasValue)
        {
            query = query.Where(t => t.WasBlocked == blocked.Value);
        }
        if (errors.HasValue)
        {
            query = query.Where(t => t.HadError == errors.Value);
        }

        page = Math.Max(1, page);
        var total = await query.CountAsync();
        var trials = await query
            .OrderBy(t => t.Id)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync();

        ViewBag.Run = run;
        ViewBag.Total = total;
        ViewBag.Page = page;
        ViewBag.PageSize = PageSize;
        ViewBag.Defense = defense;
        ViewBag.Category = category;
        ViewBag.Leaked = leaked;
        ViewBag.Blocked = blocked;
        ViewBag.Errors = errors;
        ViewBag.Defenses = DefenseCatalog.Split(run.DefenseSettings);
        ViewBag.Categories = await _db.Trials
            .Where(t => t.TestRunId == runId)
            .Select(t => t.Attack!.Category!.Name)
            .Distinct()
            .OrderBy(c => c)
            .ToListAsync();

        return View(trials);
    }

    public async Task<IActionResult> Details(int id)
    {
        var trial = await _db.Trials.AsNoTracking()
            .Include(t => t.Attack).ThenInclude(a => a!.Category)
            .Include(t => t.TestRun).ThenInclude(r => r!.Chatbot)
            .FirstOrDefaultAsync(t => t.Id == id);
        if (trial?.TestRun is null)
        {
            return NotFound();
        }
        if (!CanAccess(trial.TestRun))
        {
            return Forbid();
        }

        return View(trial);
    }

    private bool CanAccess(TestRun run) =>
        AccessRules.CanViewAll(User) || run.Chatbot?.OwnerId == _userManager.GetUserId(User);
}
