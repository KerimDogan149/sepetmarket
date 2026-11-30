using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Models.ViewModels;

namespace SepetMarket.Controllers;

[Authorize(Roles = AppRoles.CompanyManagers)]
public class CategoriesController : Controller
{
    private readonly AppDbContext _context;

    public CategoriesController(AppDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index(string? search, bool? status, int page = 1)
    {
        var query = _context.Categories
            .AsNoTracking()
            .Include(c => c.Products)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(c => c.Name.Contains(term));
        }

        if (status.HasValue)
        {
            query = query.Where(c => c.IsActive == status.Value);
        }

        var orderedQuery = query.OrderBy(c => c.Name);
        var pagedCategories = await PagedResult<Category>.CreateAsync(orderedQuery, page, pageSize: 10);

        ViewBag.Search = search;
        ViewBag.Status = status;

        return View(pagedCategories);
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View(new Category { IsActive = true });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Category model)
    {
        if (string.IsNullOrWhiteSpace(model.Name))
        {
            ModelState.AddModelError(nameof(model.Name), "Kategori adı boş bırakılamaz.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var category = new Category
        {
            Name = model.Name.Trim(),
            Description = model.Description?.Trim(),
            IsActive = model.IsActive
        };

        _context.Categories.Add(category);
        await _context.SaveChangesAsync();

        TempData["Success"] = $"'{category.Name}' kategorisi başarıyla eklendi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var category = await _context.Categories.FindAsync(id);
        if (category == null)
        {
            return NotFound();
        }

        return View(category);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, Category model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var category = await _context.Categories.FindAsync(id);
        if (category == null)
        {
            return NotFound();
        }

        category.Name = model.Name.Trim();
        category.Description = model.Description?.Trim();
        category.IsActive = model.IsActive;
        category.UpdatedAt = DateTime.Now;

        await _context.SaveChangesAsync();

        TempData["Success"] = $"'{category.Name}' kategorisi güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var category = await _context.Categories
            .FirstOrDefaultAsync(c => c.Id == id);

        if (category == null)
        {
            return NotFound();
        }

        var linkedProductCount = await _context.Products.CountAsync(p => p.CategoryId == id);
        if (linkedProductCount > 0)
        {
            TempData["Error"] = $"'{category.Name}' kategorisine bağlı {linkedProductCount} adet ürün bulunduğu için silinemez. Bunun yerine düzenleyip pasife alabilirsiniz.";
            return RedirectToAction(nameof(Index));
        }

        _context.Categories.Remove(category);
        await _context.SaveChangesAsync();

        TempData["Success"] = $"'{category.Name}' kategorisi silindi.";
        return RedirectToAction(nameof(Index));
    }
}
