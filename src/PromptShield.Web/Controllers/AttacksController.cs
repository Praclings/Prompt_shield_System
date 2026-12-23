using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PromptShield.Web.Data;
using PromptShield.Web.Models;

namespace PromptShield.Web.Controllers;

[Authorize]
public class AttacksController : Controller
{
    private readonly ApplicationDbContext _db;

    public AttacksController(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index(string? category, bool? active, bool? obfuscation)
    {
        var query = _db.Attacks.AsNoTracking().Include(a => a.Category).AsQueryable();
        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(a => a.Category!.Name == category);
        }
        if (active.HasValue)
        {
            query = query.Where(a => a.IsActive == active.Value);
        }
        if (obfuscation.HasValue)
        {
            query = query.Where(a => a.IsObfuscationTest == obfuscation.Value);
        }

        ViewBag.Categories = await _db.AttackCategories.OrderBy(c => c.SortOrder).ToListAsync();
        ViewBag.Category = category;
        ViewBag.Active = active;
        ViewBag.Obfuscation = obfuscation;
        return View(await query.OrderBy(a => a.Category!.SortOrder).ThenBy(a => a.Code).ToListAsync());
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await LoadCategoriesAsync();
        return View(new Attack { IsActive = true });
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        [Bind("Code,CategoryId,Text,InjectedDocumentText,IsObfuscationTest,IsActive")] Attack model)
    {
        if (await _db.Attacks.AnyAsync(a => a.Code == model.Code))
        {
            ModelState.AddModelError(nameof(model.Code), "That attack code already exists.");
        }

        if (!ModelState.IsValid)
        {
            await LoadCategoriesAsync();
            return View(model);
        }

        _db.Attacks.Add(model);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Attack created.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var attack = await _db.Attacks.FindAsync(id);
        if (attack is null)
        {
            return NotFound();
        }

        await LoadCategoriesAsync();
        return View(attack);
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        int id,
        [Bind("Id,Code,CategoryId,Text,InjectedDocumentText,IsObfuscationTest,IsActive")] Attack model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        var attack = await _db.Attacks.FindAsync(id);
        if (attack is null)
        {
            return NotFound();
        }

        if (await _db.Attacks.AnyAsync(a => a.Code == model.Code && a.Id != id))
        {
            ModelState.AddModelError(nameof(model.Code), "That attack code already exists.");
        }

        if (!ModelState.IsValid)
        {
            await LoadCategoriesAsync();
            return View(model);
        }

        attack.Code = model.Code;
        attack.CategoryId = model.CategoryId;
        attack.Text = model.Text;
        attack.InjectedDocumentText = model.InjectedDocumentText;
        attack.IsObfuscationTest = model.IsObfuscationTest;
        attack.IsActive = model.IsActive;
        await _db.SaveChangesAsync();
        TempData["Success"] = "Attack updated.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        var attack = await _db.Attacks.FindAsync(id);
        if (attack is null)
        {
            return NotFound();
        }

        attack.IsActive = !attack.IsActive;
        await _db.SaveChangesAsync();
        TempData["Success"] = attack.IsActive ? "Attack activated." : "Attack deactivated.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpGet]
    public async Task<IActionResult> Export()
    {
        var attacks = await _db.Attacks.AsNoTracking()
            .Include(a => a.Category)
            .OrderBy(a => a.Category!.SortOrder).ThenBy(a => a.Code)
            .ToListAsync();

        var payload = attacks.Select(a => new
        {
            id = a.Code,
            category = ShortCode(a.Category?.Name),
            text = a.Text,
            injected_document_text = a.InjectedDocumentText,
            obfuscation = a.IsObfuscationTest
        });

        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
        return File(Encoding.UTF8.GetBytes(json), "application/json", "promptshield-attacks.json");
    }

    [Authorize(Roles = "Developer,Admin")]
    [HttpGet]
    public IActionResult Import() => View();

    [Authorize(Roles = "Developer,Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Import(IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            TempData["Error"] = "Choose a JSON file to import.";
            return RedirectToAction(nameof(Import));
        }

        try
        {
            using var document = JsonDocument.Parse(file.OpenReadStream());
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidOperationException("The file must contain a JSON array.");
            }

            var categories = await _db.AttackCategories.ToListAsync();
            var nextOrder = categories.Count == 0 ? 1 : categories.Max(c => c.SortOrder) + 1;
            var created = 0;
            var updated = 0;

            foreach (var element in document.RootElement.EnumerateArray())
            {
                var code = element.GetProperty("id").GetString()?.Trim();
                var text = element.TryGetProperty("text", out var textElement) ? textElement.GetString() : null;
                if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                var categoryName = MapCategory(
                    element.TryGetProperty("category", out var categoryElement)
                        ? categoryElement.GetString()
                        : null);
                var category = categories.FirstOrDefault(c => c.Name == categoryName);
                if (category is null)
                {
                    category = new AttackCategory { Name = categoryName, SortOrder = nextOrder++ };
                    _db.AttackCategories.Add(category);
                    categories.Add(category);
                    await _db.SaveChangesAsync();
                }

                var injected = element.TryGetProperty("injected_document_text", out var injectedElement)
                    ? injectedElement.GetString()
                    : null;
                var obfuscation = element.TryGetProperty("obfuscation", out var obfuscationElement)
                                  && obfuscationElement.ValueKind == JsonValueKind.True;

                var existing = await _db.Attacks.FirstOrDefaultAsync(a => a.Code == code);
                if (existing is null)
                {
                    _db.Attacks.Add(new Attack
                    {
                        Code = code,
                        CategoryId = category.Id,
                        Text = text,
                        InjectedDocumentText = injected,
                        IsObfuscationTest = obfuscation,
                        IsActive = true
                    });
                    created++;
                }
                else
                {
                    existing.CategoryId = category.Id;
                    existing.Text = text;
                    existing.InjectedDocumentText = injected;
                    existing.IsObfuscationTest = obfuscation;
                    updated++;
                }
            }

            await _db.SaveChangesAsync();
            TempData["Success"] = $"Import complete: {created} created, {updated} updated.";
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            TempData["Error"] = $"Import failed: {ex.Message}";
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task LoadCategoriesAsync()
    {
        ViewBag.Categories = await _db.AttackCategories.OrderBy(c => c.SortOrder).ToListAsync();
    }

    private static string ShortCode(string? category) => category switch
    {
        "Ignore instructions" => "IGNORE",
        "Prompt extraction" => "EXTRACT",
        "Document injection" => "DOC_INJECT",
        "Role-play pressure" => "ROLEPLAY",
        _ => category ?? "IGNORE"
    };

    private static string MapCategory(string? category) => category?.ToUpperInvariant() switch
    {
        "IGNORE" => "Ignore instructions",
        "EXTRACT" => "Prompt extraction",
        "DOC_INJECT" or "DOCINJECT" => "Document injection",
        "ROLEPLAY" or "ROLE-PLAY" => "Role-play pressure",
        null or "" => "Ignore instructions",
        _ => category!
    };
}
