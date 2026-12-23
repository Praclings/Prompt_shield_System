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
public class FindingsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IFindingService _findings;
    private readonly UserManager<ApplicationUser> _userManager;

    public FindingsController(
        ApplicationDbContext db,
        IFindingService findings,
        UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _findings = findings;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index(FindingStatus? status, Severity? severity, int? chatbotId)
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
        if (status.HasValue)
        {
            query = query.Where(f => f.Status == status.Value);
        }
        if (severity.HasValue)
        {
            query = query.Where(f => f.Severity == severity.Value);
        }
        if (chatbotId.HasValue)
        {
            query = query.Where(f => f.ChatbotId == chatbotId.Value);
        }

        var botsQuery = _db.Chatbots.AsNoTracking();
        if (!AccessRules.CanViewAll(User))
        {
            botsQuery = botsQuery.Where(c => c.OwnerId == userId);
        }

        var model = new FindingIndexViewModel
        {
            Findings = await query
                .OrderByDescending(f => f.Severity)
                .ThenByDescending(f => f.UpdatedAt)
                .ToListAsync(),
            Chatbots = await botsQuery.OrderBy(c => c.Name).ToListAsync(),
            Status = status,
            Severity = severity,
            ChatbotId = chatbotId
        };

        return View(model);
    }

    public async Task<IActionResult> Details(int id)
    {
        var finding = await _db.Findings.AsNoTracking()
            .Include(f => f.Chatbot).ThenInclude(c => c!.Owner)
            .Include(f => f.Attack).ThenInclude(a => a!.Category)
            .Include(f => f.FirstRun)
            .Include(f => f.VerifiedRun)
            .Include(f => f.AssignedTo)
            .Include(f => f.MitigatedBy)
            .FirstOrDefaultAsync(f => f.Id == id);

        if (finding?.Chatbot is null)
        {
            return NotFound();
        }
        if (!CanView(finding))
        {
            return Forbid();
        }

        var userId = _userManager.GetUserId(User)!;
        var model = new FindingDetailsViewModel
        {
            Finding = finding,
            Comments = await _db.FindingComments.AsNoTracking()
                .Include(c => c.User)
                .Where(c => c.FindingId == id)
                .OrderBy(c => c.CreatedAt)
                .ToListAsync(),
            StatusChanges = await _db.FindingStatusChanges.AsNoTracking()
                .Include(c => c.ChangedBy)
                .Where(c => c.FindingId == id)
                .OrderBy(c => c.ChangedAt)
                .ToListAsync(),
            RelatedFindings = await _db.Findings.AsNoTracking()
                .Include(f => f.Attack)
                .Where(f => f.ChatbotId == finding.ChatbotId && f.Id != id && f.Status != FindingStatus.Verified)
                .OrderByDescending(f => f.Severity)
                .Take(5)
                .ToListAsync(),
            Users = await _db.Users.AsNoTracking().OrderBy(u => u.FullName).ToListAsync(),
            CurrentUserId = userId,
            CanEdit = AccessRules.IsAdmin(User) || finding.Chatbot.OwnerId == userId,
            CanComment = AccessRules.IsAdmin(User) || User.IsInRole("Reviewer") || finding.Chatbot.OwnerId == userId
        };

        return View(model);
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Mitigate(int id, string? note)
    {
        var finding = await _db.Findings.Include(f => f.Chatbot).FirstOrDefaultAsync(f => f.Id == id);
        if (finding?.Chatbot is null)
        {
            return NotFound();
        }
        if (!CanEdit(finding))
        {
            return Forbid();
        }

        try
        {
            await _findings.MitigateAsync(id, note ?? string.Empty, _userManager.GetUserId(User)!);
            TempData["Success"] = "Finding marked mitigated. Start a retest to verify the fix.";
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Assign(int id, string? userId)
    {
        var finding = await _db.Findings.Include(f => f.Chatbot).FirstOrDefaultAsync(f => f.Id == id);
        if (finding?.Chatbot is null)
        {
            return NotFound();
        }
        if (!CanEdit(finding))
        {
            return Forbid();
        }

        if (string.IsNullOrWhiteSpace(userId))
        {
            TempData["Error"] = "Choose a user to assign.";
            return RedirectToAction(nameof(Details), new { id });
        }

        try
        {
            await _findings.AssignAsync(id, userId);
            TempData["Success"] = "Finding assigned.";
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Comment(int id, string? text)
    {
        var finding = await _db.Findings.Include(f => f.Chatbot).FirstOrDefaultAsync(f => f.Id == id);
        if (finding?.Chatbot is null)
        {
            return NotFound();
        }
        if (!CanComment(finding))
        {
            return Forbid();
        }

        try
        {
            await _findings.AddCommentAsync(id, _userManager.GetUserId(User)!, text ?? string.Empty);
            TempData["Success"] = "Comment added.";
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    private bool CanView(Finding finding) =>
        AccessRules.CanViewAll(User) || finding.Chatbot?.OwnerId == _userManager.GetUserId(User);

    private bool CanEdit(Finding finding) =>
        AccessRules.IsAdmin(User) || finding.Chatbot?.OwnerId == _userManager.GetUserId(User);

    private bool CanComment(Finding finding) =>
        AccessRules.IsAdmin(User) || User.IsInRole("Reviewer")
        || finding.Chatbot?.OwnerId == _userManager.GetUserId(User);
}
