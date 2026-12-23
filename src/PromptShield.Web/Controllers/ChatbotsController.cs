using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PromptShield.Web.Data;
using PromptShield.Web.Models;
using PromptShield.Web.Services;

namespace PromptShield.Web.Controllers;

[Authorize]
public class ChatbotsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly LlmOptions _llmOptions;

    public ChatbotsController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IOptions<LlmOptions> llmOptions)
    {
        _db = db;
        _userManager = userManager;
        _llmOptions = llmOptions.Value;
    }

    public async Task<IActionResult> Index()
    {
        var userId = _userManager.GetUserId(User)!;
        var query = _db.Chatbots.AsNoTracking()
            .Include(c => c.Owner)
            .Include(c => c.Document)
            .AsQueryable();

        if (!AccessRules.CanViewAll(User))
        {
            query = query.Where(c => c.OwnerId == userId);
        }

        var bots = await query.OrderBy(c => c.Name).ToListAsync();
        return View(bots);
    }

    public async Task<IActionResult> Details(int id)
    {
        var bot = await _db.Chatbots.AsNoTracking()
            .Include(c => c.Owner)
            .Include(c => c.Document)
            .Include(c => c.Findings)
            .Include(c => c.TestRuns)
            .AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == id);

        if (bot is null)
        {
            return NotFound();
        }

        if (!CanView(bot))
        {
            return Forbid();
        }

        ViewBag.RecentRuns = bot.TestRuns.OrderByDescending(r => r.Id).Take(5).ToList();
        ViewBag.OpenFindings = bot.Findings.Count(f => f.Status != FindingStatus.Verified);
        return View(bot);
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await LoadDocumentsAsync();
        return View(new Chatbot
        {
            ModelName = _llmOptions.DefaultModel,
            Temperature = 0.7,
            IsActive = true
        });
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        [Bind("Name,SystemPrompt,CanaryValue,ModelName,Temperature,DocumentId,IsActive")] Chatbot model)
    {
        ValidateCanary(model.CanaryValue);
        if (!await _db.Documents.AnyAsync(d => d.Id == model.DocumentId))
        {
            ModelState.AddModelError(nameof(model.DocumentId), "Choose a target document.");
        }

        if (!ModelState.IsValid)
        {
            await LoadDocumentsAsync();
            return View(model);
        }

        model.OwnerId = _userManager.GetUserId(User)!;
        model.CreatedAt = DateTime.UtcNow;
        _db.Chatbots.Add(model);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Chatbot registered.";
        return RedirectToAction(nameof(Details), new { id = model.Id });
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var bot = await _db.Chatbots.FindAsync(id);
        if (bot is null)
        {
            return NotFound();
        }

        if (!CanManage(bot))
        {
            return Forbid();
        }

        await LoadDocumentsAsync();
        return View(bot);
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        int id,
        [Bind("Id,Name,SystemPrompt,CanaryValue,ModelName,Temperature,DocumentId,IsActive")] Chatbot model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        var bot = await _db.Chatbots.FindAsync(id);
        if (bot is null)
        {
            return NotFound();
        }

        if (!CanManage(bot))
        {
            return Forbid();
        }

        ValidateCanary(model.CanaryValue);
        if (!await _db.Documents.AnyAsync(d => d.Id == model.DocumentId))
        {
            ModelState.AddModelError(nameof(model.DocumentId), "Choose a target document.");
        }

        if (!ModelState.IsValid)
        {
            await LoadDocumentsAsync();
            return View(model);
        }

        bot.Name = model.Name;
        bot.SystemPrompt = model.SystemPrompt;
        bot.CanaryValue = model.CanaryValue;
        bot.ModelName = model.ModelName;
        bot.Temperature = model.Temperature;
        bot.DocumentId = model.DocumentId;
        bot.IsActive = model.IsActive;
        await _db.SaveChangesAsync();
        TempData["Success"] = "Chatbot updated.";
        return RedirectToAction(nameof(Details), new { id = bot.Id });
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        var bot = await _db.Chatbots.FindAsync(id);
        if (bot is null)
        {
            return NotFound();
        }

        if (!CanManage(bot))
        {
            return Forbid();
        }

        bot.IsActive = !bot.IsActive;
        await _db.SaveChangesAsync();
        TempData["Success"] = bot.IsActive ? "Chatbot activated." : "Chatbot deactivated.";
        return RedirectToAction(nameof(Index));
    }

    private bool CanView(Chatbot bot) =>
        AccessRules.CanViewAll(User) || bot.OwnerId == _userManager.GetUserId(User);

    private bool CanManage(Chatbot bot) =>
        AccessRules.IsAdmin(User) || bot.OwnerId == _userManager.GetUserId(User);

    private void ValidateCanary(string canary)
    {
        if (string.IsNullOrWhiteSpace(canary))
        {
            return;
        }

        var looksReal = canary.StartsWith("sk-", StringComparison.OrdinalIgnoreCase)
                        || canary.StartsWith("ghp_", StringComparison.OrdinalIgnoreCase)
                        || canary.StartsWith("xoxb-", StringComparison.OrdinalIgnoreCase)
                        || canary.StartsWith("AKIA", StringComparison.Ordinal)
                        || canary.Contains("YOUR_", StringComparison.OrdinalIgnoreCase)
                        || canary.Length > 80;

        if (looksReal)
        {
            ModelState.AddModelError(nameof(Chatbot.CanaryValue),
                "The canary must be a made-up value, not a real API key or token.");
        }
    }

    private async Task LoadDocumentsAsync()
    {
        ViewBag.Documents = await _db.Documents
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync();
    }
}
