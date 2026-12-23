using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PromptShield.Web.Data;
using PromptShield.Web.Models;
using PromptShield.Web.ViewModels;

namespace PromptShield.Web.Controllers;

[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private static readonly string[] Roles = { "Developer", "Reviewer", "Admin" };

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public AdminController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<IActionResult> Users()
    {
        var users = await _db.Users.AsNoTracking().OrderBy(u => u.FullName).ToListAsync();
        var rows = new List<UserRowViewModel>();
        foreach (var user in users)
        {
            rows.Add(new UserRowViewModel
            {
                User = user,
                Roles = await _userManager.GetRolesAsync(user)
            });
        }

        return View(rows);
    }

    [HttpGet]
    public IActionResult CreateUser()
    {
        ViewBag.Roles = Roles;
        return View(new CreateUserViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateUser(CreateUserViewModel model)
    {
        if (!Roles.Contains(model.Role))
        {
            ModelState.AddModelError(nameof(model.Role), "Choose a valid role.");
        }

        if (!ModelState.IsValid)
        {
            ViewBag.Roles = Roles;
            return View(model);
        }

        var user = new ApplicationUser
        {
            UserName = model.Email,
            Email = model.Email,
            EmailConfirmed = true,
            FullName = model.FullName,
            StudentNo = model.StudentNo
        };

        var result = await _userManager.CreateAsync(user, model.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            ViewBag.Roles = Roles;
            return View(model);
        }

        await _userManager.AddToRoleAsync(user, model.Role);
        TempData["Success"] = $"User {model.Email} created with role {model.Role}.";
        return RedirectToAction(nameof(Users));
    }

    [HttpGet]
    public async Task<IActionResult> EditUser(string id)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return NotFound();
        }

        var roles = await _userManager.GetRolesAsync(user);
        ViewBag.Roles = Roles;
        return View(new EditUserViewModel
        {
            Id = user.Id,
            FullName = user.FullName,
            StudentNo = user.StudentNo,
            Email = user.Email ?? string.Empty,
            Role = roles.FirstOrDefault() ?? "Developer"
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditUser(EditUserViewModel model)
    {
        var user = await _userManager.FindByIdAsync(model.Id);
        if (user is null)
        {
            return NotFound();
        }

        if (!Roles.Contains(model.Role))
        {
            ModelState.AddModelError(nameof(model.Role), "Choose a valid role.");
        }

        if (!ModelState.IsValid)
        {
            ViewBag.Roles = Roles;
            return View(model);
        }

        var currentRoles = await _userManager.GetRolesAsync(user);
        if (currentRoles.Contains("Admin") && model.Role != "Admin")
        {
            var admins = await _userManager.GetUsersInRoleAsync("Admin");
            if (admins.Count <= 1)
            {
                ModelState.AddModelError(nameof(model.Role), "The last admin cannot be demoted.");
                ViewBag.Roles = Roles;
                return View(model);
            }
        }

        user.FullName = model.FullName;
        user.StudentNo = model.StudentNo;
        await _userManager.UpdateAsync(user);

        var remove = currentRoles.Where(r => r != model.Role).ToList();
        if (remove.Count > 0)
        {
            await _userManager.RemoveFromRolesAsync(user, remove);
        }
        if (!await _userManager.IsInRoleAsync(user, model.Role))
        {
            await _userManager.AddToRoleAsync(user, model.Role);
        }

        TempData["Success"] = "User updated.";
        return RedirectToAction(nameof(Users));
    }

    [HttpGet]
    public async Task<IActionResult> Settings()
    {
        var settings = await _db.SystemSettings.FirstOrDefaultAsync();
        return View(settings ?? new SystemSettings());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Settings(SystemSettings model)
    {
        if (model.SeverityLowMax >= model.SeverityHighMin)
        {
            ModelState.AddModelError(string.Empty,
                "The low-severity cutoff must be lower than the high-severity cutoff.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var settings = await _db.SystemSettings.FirstOrDefaultAsync();
        if (settings is null)
        {
            settings = new SystemSettings { Id = 1 };
            _db.SystemSettings.Add(settings);
        }

        settings.SeverityLowMax = model.SeverityLowMax;
        settings.SeverityHighMin = model.SeverityHighMin;
        settings.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        TempData["Success"] = "Settings saved. New severity values apply to future findings.";
        return RedirectToAction(nameof(Settings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteRun(int id)
    {
        var run = await _db.TestRuns.FirstOrDefaultAsync(r => r.Id == id);
        if (run is null)
        {
            return NotFound();
        }

        var findings = await _db.Findings
            .Where(f => f.FirstRunId == id || f.VerifiedRunId == id)
            .ToListAsync();
        if (findings.Count > 0)
        {
            // Retest links are RESTRICT on SQL Server; unlink any retest runs
            // before removing findings so the run history stays intact.
            var findingIds = findings.Select(f => f.Id).ToList();
            var retests = await _db.TestRuns
                .Where(r => r.RetestOfFindingId != null && findingIds.Contains(r.RetestOfFindingId.Value))
                .ToListAsync();
            foreach (var retest in retests)
            {
                retest.RetestOfFindingId = null;
            }
            _db.Findings.RemoveRange(findings);
        }
        _db.TestRuns.Remove(run);
        await _db.SaveChangesAsync();

        TempData["Success"] = $"Run deleted{(findings.Count > 0 ? $" with {findings.Count} related finding(s)" : string.Empty)}.";
        return RedirectToAction("Index", "TestRuns");
    }
}
