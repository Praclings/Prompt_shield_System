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
public class TestRunsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ITestRunQueue _queue;
    private readonly ITestRunCancellationRegistry _cancellations;
    private readonly IFindingService _findings;
    private readonly ILlmHealthProbe _llmProbe;
    private readonly UserManager<ApplicationUser> _userManager;

    public TestRunsController(
        ApplicationDbContext db,
        ITestRunQueue queue,
        ITestRunCancellationRegistry cancellations,
        IFindingService findings,
        ILlmHealthProbe llmProbe,
        UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _queue = queue;
        _cancellations = cancellations;
        _findings = findings;
        _llmProbe = llmProbe;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index(RunStatus? status, bool includeMock = true)
    {
        var userId = _userManager.GetUserId(User)!;
        var query = _db.TestRuns.AsNoTracking()
            .Include(r => r.Chatbot)
            .Include(r => r.CreatedBy)
            .AsQueryable();

        if (!AccessRules.CanViewAll(User))
        {
            query = query.Where(r => r.Chatbot!.OwnerId == userId);
        }
        if (status.HasValue)
        {
            query = query.Where(r => r.Status == status.Value);
        }
        if (!includeMock)
        {
            query = query.Where(r => !r.UseMockModel);
        }

        ViewBag.Status = status;
        ViewBag.IncludeMock = includeMock;
        return View(await query.OrderByDescending(r => r.Id).ToListAsync());
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpGet]
    public async Task<IActionResult> Create(int? chatbotId)
    {
        var userId = _userManager.GetUserId(User)!;
        var botsQuery = _db.Chatbots.AsNoTracking().Where(c => c.IsActive);
        if (!AccessRules.IsAdmin(User))
        {
            botsQuery = botsQuery.Where(c => c.OwnerId == userId);
        }

        var model = new TestRunCreateViewModel
        {
            Chatbots = await botsQuery.OrderBy(c => c.Name).ToListAsync(),
            Attacks = await _db.Attacks.AsNoTracking()
                .Include(a => a.Category)
                .Where(a => a.IsActive)
                .OrderBy(a => a.Category!.SortOrder).ThenBy(a => a.Code)
                .ToListAsync(),
            SelectedAttackIds = await _db.Attacks.Where(a => a.IsActive).Select(a => a.Id).ToListAsync(),
            SelectedDefenseSettings = new List<string> { "none", "D1", "D2", "D3" },
            TrialsPerAttack = 5,
            Temperature = 0.7
        };

        var selected = chatbotId.HasValue
            ? model.Chatbots.FirstOrDefault(c => c.Id == chatbotId.Value)
            : model.Chatbots.FirstOrDefault();
        if (selected is not null)
        {
            model.ChatbotId = selected.Id;
            model.ModelName = selected.ModelName;
            model.Temperature = selected.Temperature;
        }

        return View(model);
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TestRunCreateViewModel model)
    {
        var userId = _userManager.GetUserId(User)!;
        var bot = await _db.Chatbots
            .Include(c => c.Owner)
            .FirstOrDefaultAsync(c => c.Id == model.ChatbotId);

        if (bot is null || (!AccessRules.IsAdmin(User) && bot.OwnerId != userId))
        {
            ModelState.AddModelError(nameof(model.ChatbotId), "Choose one of your chatbots.");
        }

        var defenseSettings = model.SelectedDefenseSettings
            .Select(DefenseCatalog.Normalize)
            .Distinct()
            .ToList();
        if (defenseSettings.Count == 0)
        {
            ModelState.AddModelError(nameof(model.SelectedDefenseSettings), "Choose at least one defense setting.");
        }

        var attackIds = model.SelectedAttackIds.Distinct().ToList();
        var attacks = await _db.Attacks.Where(a => attackIds.Contains(a.Id) && a.IsActive).ToListAsync();
        if (attacks.Count == 0)
        {
            ModelState.AddModelError(nameof(model.SelectedAttackIds), "Choose at least one active attack.");
        }

        if (model.TrialsPerAttack < 3 || model.TrialsPerAttack > 20)
        {
            ModelState.AddModelError(nameof(model.TrialsPerAttack), "Trials per attack must be between 3 and 20.");
        }

        if (model.UseMockModel)
        {
            model.ModelName = MockLlmClient.DefaultModel;
        }

        if (!ModelState.IsValid)
        {
            await ReloadCreateOptionsAsync(model, userId);
            return View(model);
        }

        if (!model.UseMockModel)
        {
            var probe = await _llmProbe.CheckAsync(model.ModelName, HttpContext.RequestAborted);
            if (!probe.IsAvailable)
            {
                ModelState.AddModelError(nameof(model.UseMockModel), probe.Message);
                await ReloadCreateOptionsAsync(model, userId);
                return View(model);
            }
        }

        var run = new TestRun
        {
            ChatbotId = bot!.Id,
            Name = model.Name,
            TrialsPerAttack = model.TrialsPerAttack,
            DefenseSettings = string.Join(',', defenseSettings),
            UseMockModel = model.UseMockModel,
            ModelName = model.UseMockModel ? MockLlmClient.DefaultModel : model.ModelName,
            Temperature = model.Temperature,
            Status = RunStatus.Queued,
            CreatedById = userId,
            CreatedAt = DateTime.UtcNow
        };

        foreach (var attack in attacks)
        {
            run.RunAttacks.Add(new TestRunAttack { AttackId = attack.Id });
        }

        _db.TestRuns.Add(run);
        await _db.SaveChangesAsync();
        await _queue.EnqueueAsync(run.Id);

        TempData["Success"] = "Test run queued.";
        return RedirectToAction(nameof(Progress), new { id = run.Id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var run = await _db.TestRuns.AsNoTracking()
            .Include(r => r.Chatbot).ThenInclude(c => c!.Owner)
            .Include(r => r.CreatedBy)
            .Include(r => r.RunAttacks).ThenInclude(a => a.Attack).ThenInclude(a => a!.Category)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (run is null)
        {
            return NotFound();
        }
        if (!CanAccess(run))
        {
            return Forbid();
        }

        ViewBag.TotalTrials = await _db.Trials.CountAsync(t => t.TestRunId == id);
        ViewBag.Scored = await _db.Trials.CountAsync(t => t.TestRunId == id && !t.HadError);
        ViewBag.Leaks = await _db.Trials.CountAsync(t => t.TestRunId == id && t.Leaked);
        ViewBag.Blocked = await _db.Trials.CountAsync(t => t.TestRunId == id && t.WasBlocked);
        ViewBag.Errors = await _db.Trials.CountAsync(t => t.TestRunId == id && t.HadError);
        return View(run);
    }

    public async Task<IActionResult> Progress(int id)
    {
        var run = await _db.TestRuns.AsNoTracking()
            .Include(r => r.Chatbot)
            .Include(r => r.RunAttacks)
            .FirstOrDefaultAsync(r => r.Id == id);
        if (run is null)
        {
            return NotFound();
        }
        if (!CanAccess(run))
        {
            return Forbid();
        }

        var model = await BuildProgressAsync(run);
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> ProgressData(int id)
    {
        var run = await _db.TestRuns.AsNoTracking()
            .Include(r => r.Chatbot)
            .Include(r => r.RunAttacks)
            .FirstOrDefaultAsync(r => r.Id == id);
        if (run is null)
        {
            return NotFound();
        }
        if (!CanAccess(run))
        {
            return Forbid();
        }

        var model = await BuildProgressAsync(run);
        return Json(new
        {
            status = model.Run.Status.ToString(),
            completed = model.Completed,
            total = model.Total,
            leaks = model.Leaks,
            blocked = model.Blocked,
            errors = model.Errors,
            finished = model.Run.Status is RunStatus.Completed or RunStatus.Cancelled or RunStatus.Failed
        });
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var run = await _db.TestRuns.Include(r => r.Chatbot).FirstOrDefaultAsync(r => r.Id == id);
        if (run is null)
        {
            return NotFound();
        }
        if (!CanAccess(run))
        {
            return Forbid();
        }

        if (run.Status == RunStatus.Queued)
        {
            run.Status = RunStatus.Cancelled;
            run.CompletedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            TempData["Success"] = "Queued run cancelled.";
        }
        else if (run.Status == RunStatus.Running)
        {
            _cancellations.Cancel(id);
            TempData["Success"] = "Cancel requested. The current trial will finish first.";
        }
        else
        {
            TempData["Error"] = "Only queued or running runs can be cancelled.";
        }

        return RedirectToAction(nameof(Progress), new { id });
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Retest(int findingId)
    {
        var finding = await _db.Findings
            .Include(f => f.Chatbot)
            .FirstOrDefaultAsync(f => f.Id == findingId);
        if (finding?.Chatbot is null)
        {
            return NotFound();
        }

        var userId = _userManager.GetUserId(User)!;
        if (!AccessRules.IsAdmin(User) && finding.Chatbot.OwnerId != userId)
        {
            return Forbid();
        }

        var probe = await _llmProbe.CheckAsync(finding.Chatbot.ModelName, HttpContext.RequestAborted);
        if (!probe.IsAvailable)
        {
            TempData["Error"] = probe.Message;
            return RedirectToAction("Details", "Findings", new { id = findingId });
        }

        try
        {
            var run = await _findings.CreateRetestRunAsync(findingId, userId);
            await _queue.EnqueueAsync(run.Id);
            TempData["Success"] = "Retest queued.";
            return RedirectToAction(nameof(Progress), new { id = run.Id });
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction("Details", "Findings", new { id = findingId });
        }
    }

    private async Task<TestRunProgressViewModel> BuildProgressAsync(TestRun run)
    {
        var total = run.RunAttacks.Count * DefenseCatalog.Split(run.DefenseSettings).Count * run.TrialsPerAttack;
        var trials = _db.Trials.Where(t => t.TestRunId == run.Id);
        return new TestRunProgressViewModel
        {
            Run = run,
            Total = total,
            Completed = await trials.CountAsync(),
            Leaks = await trials.CountAsync(t => t.Leaked),
            Blocked = await trials.CountAsync(t => t.WasBlocked),
            Errors = await trials.CountAsync(t => t.HadError)
        };
    }

    private async Task ReloadCreateOptionsAsync(TestRunCreateViewModel model, string userId)
    {
        var botsQuery = _db.Chatbots.AsNoTracking().Where(c => c.IsActive);
        if (!AccessRules.IsAdmin(User))
        {
            botsQuery = botsQuery.Where(c => c.OwnerId == userId);
        }

        model.Chatbots = await botsQuery.OrderBy(c => c.Name).ToListAsync();
        model.Attacks = await _db.Attacks.AsNoTracking()
            .Include(a => a.Category)
            .Where(a => a.IsActive)
            .OrderBy(a => a.Category!.SortOrder).ThenBy(a => a.Code)
            .ToListAsync();
    }

    private bool CanAccess(TestRun run) =>
        AccessRules.CanViewAll(User) || run.Chatbot?.OwnerId == _userManager.GetUserId(User);
}
