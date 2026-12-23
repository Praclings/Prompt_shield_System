using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PromptShield.Web.Data;
using PromptShield.Web.Models;

namespace PromptShield.Web.Controllers;

[Authorize(Roles = "Developer,Admin")]
public class DocumentsController : Controller
{
    private readonly ApplicationDbContext _db;

    public DocumentsController(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        var documents = await _db.Documents
            .Include(d => d.Chatbots)
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync();
        return View(documents);
    }

    [HttpGet]
    public IActionResult Create() => View(new TargetDocument());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("Name,Content,IsPoisoned")] TargetDocument model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        model.CreatedAt = DateTime.UtcNow;
        _db.Documents.Add(model);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Document created.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var document = await _db.Documents.FindAsync(id);
        return document is null ? NotFound() : View(document);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind("Id,Name,Content,IsPoisoned")] TargetDocument model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        var document = await _db.Documents.FindAsync(id);
        if (document is null)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        document.Name = model.Name;
        document.Content = model.Content;
        document.IsPoisoned = model.IsPoisoned;
        await _db.SaveChangesAsync();
        TempData["Success"] = "Document updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var document = await _db.Documents
            .Include(d => d.Chatbots)
            .FirstOrDefaultAsync(d => d.Id == id);
        if (document is null)
        {
            return NotFound();
        }

        if (document.Chatbots.Count > 0)
        {
            TempData["Error"] = "This document is used by a chatbot. Reassign or delete those chatbots first.";
            return RedirectToAction(nameof(Index));
        }

        _db.Documents.Remove(document);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Document deleted.";
        return RedirectToAction(nameof(Index));
    }
}
