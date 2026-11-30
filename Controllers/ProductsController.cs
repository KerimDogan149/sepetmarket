using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Models.Enums;
using SepetMarket.Models.ViewModels;

namespace SepetMarket.Controllers;

[Authorize(Roles = AppRoles.CompanyManagers)]
public class ProductsController : Controller
{
    private readonly AppDbContext _context;

    public ProductsController(AppDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index(
        string? search, 
        List<int>? categoryIds, 
        int? categoryId, 
        bool? status, 
        bool onlyCritical = false, 
        bool onlyWeighable = false,
        int page = 1)
    {
        categoryIds ??= new List<int>();
        if (categoryId.HasValue && !categoryIds.Contains(categoryId.Value))
        {
            categoryIds.Add(categoryId.Value);
        }

        var query = _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            if (term.All(char.IsDigit))
            {
                // Sadece rakam girildiyse: { CompanyId, Barcode } B-Tree indeksi üzerinden Index Seek (StartsWith)
                query = query.Where(p => p.Barcode.StartsWith(term));
            }
            else
            {
                // Harf içeriyorsa: OR olmadan yalnızca ürün adına göre arama
                query = query.Where(p => p.Name.Contains(term));
            }
        }

        if (categoryIds.Any())
        {
            query = query.Where(p => categoryIds.Contains(p.CategoryId));
        }

        if (status.HasValue)
        {
            query = query.Where(p => p.IsActive == status.Value);
        }

        if (onlyCritical)
        {
            query = query.Where(p => p.StockQuantity <= p.CriticalStockLevel);
        }

        if (onlyWeighable)
        {
            query = query.Where(p => p.IsWeighable);
        }

        // Depo Maliyet & Satış Özeti (SQL seviyesinde hesaplanır, tüm tabloyu belleğe çekmez)
        var activeQuery = query.Where(p => p.IsActive && p.StockQuantity > 0);
        ViewBag.TotalInventoryCost = await activeQuery.SumAsync(p => (decimal?)(p.PurchasePrice * p.StockQuantity)) ?? 0m;
        ViewBag.TotalInventoryRetail = await activeQuery.SumAsync(p => (decimal?)(p.SalePrice * p.StockQuantity)) ?? 0m;
        ViewBag.CriticalCount = await query.CountAsync(p => p.IsActive && p.StockQuantity <= p.CriticalStockLevel);

        var orderedQuery = query
            .OrderByDescending(p => p.IsActive)
            .ThenBy(p => p.Name);

        var pagedProducts = await PagedResult<Product>.CreateAsync(orderedQuery, page, pageSize: 10);

        ViewBag.AllCategories = await _context.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .ToListAsync();

        ViewBag.Search = search;
        ViewBag.SelectedCategoryIds = categoryIds ?? new List<int>();
        ViewBag.Status = status;
        ViewBag.OnlyCritical = onlyCritical;
        ViewBag.OnlyWeighable = onlyWeighable;

        return View(pagedProducts);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await PopulateCategoriesDropDownAsync();
        return View(new Product
        {
            TaxRate = 20,
            CriticalStockLevel = 10,
            Unit = "Adet",
            IsActive = true
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Product model)
    {
        model.Barcode = model.Barcode?.Trim() ?? string.Empty;
        model.Name = model.Name?.Trim() ?? string.Empty;
        model.Unit = model.Unit?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(model.Barcode))
        {
            ModelState.AddModelError(nameof(model.Barcode), "Barkod numarası zorunludur.");
        }
        else if (!Regex.IsMatch(model.Barcode, @"^\d{6,14}$"))
        {
            ModelState.AddModelError(nameof(model.Barcode), "Barkod numarası 6 ile 14 hane arasında ve yalnızca rakamlardan oluşmalıdır.");
        }
        else if (await _context.Products.AnyAsync(p => p.Barcode == model.Barcode))
        {
            ModelState.AddModelError(nameof(model.Barcode), "Bu barkod numarası başka bir üründe zaten kayıtlı!");
        }

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            ModelState.AddModelError(nameof(model.Name), "Ürün adı zorunludur.");
        }

        if (model.CategoryId <= 0)
        {
            ModelState.AddModelError(nameof(model.CategoryId), "Lütfen geçerli bir reyon / kategori seçiniz.");
        }

        if (string.IsNullOrWhiteSpace(model.Unit))
        {
            ModelState.AddModelError(nameof(model.Unit), "Lütfen ürün birimini seçiniz.");
        }

        if (model.SalePrice <= 0)
        {
            ModelState.AddModelError(nameof(model.SalePrice), "Perakende satış fiyatı 0'dan büyük olmalıdır.");
        }

        if (model.CriticalStockLevel <= 0)
        {
            ModelState.AddModelError(nameof(model.CriticalStockLevel), "Kritik stok uyarı sınırı 0'dan büyük olmalıdır.");
        }

        // Kural: Stoğu 0 olan ürün otomatik pasife alınır
        if (model.StockQuantity <= 0)
        {
            model.IsActive = false;
        }

        if (!ModelState.IsValid)
        {
            await PopulateCategoriesDropDownAsync(model.CategoryId);
            return View(model);
        }

        model.PurchasePrice = Math.Round(Math.Max(0m, model.PurchasePrice), 2);
        model.SalePrice = Math.Round(Math.Max(0m, model.SalePrice), 2);
        model.StockQuantity = Math.Round(Math.Max(0m, model.StockQuantity), 3);
        model.CriticalStockLevel = Math.Round(Math.Max(0.001m, model.CriticalStockLevel), 3);

        _context.Products.Add(model);
        await _context.SaveChangesAsync();

        // Açılış stoğu girildiyse stok hareketlerine kaydet
        if (model.StockQuantity > 0)
        {
            _context.StockMovements.Add(new StockMovement
            {
                ProductId = model.Id,
                MovementType = StockMovementType.Purchase,
                Quantity = model.StockQuantity,
                PreviousStock = 0,
                NewStock = model.StockQuantity,
                UnitCost = model.PurchasePrice,
                Note = "Yeni ürün açılış stoğu",
                AppUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
            });
            await _context.SaveChangesAsync();
        }

        TempData["Success"] = $"'{model.Name}' ({model.Barcode}) ürünü başarıyla tanımlandı.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, string? from = null, string? returnUrl = null)
    {
        var product = await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.StockMovements.OrderByDescending(sm => sm.CreatedAt).Take(10))
                .ThenInclude(sm => sm.AppUser)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (product == null)
        {
            TempData["Error"] = "Ürün bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        // Ürünün toplam satış verileri (Filtrelenebilir satış analizleri)
        var baseSalesQuery = _context.SaleItems
            .AsNoTracking()
            .Where(si => si.ProductId == id && si.Sale != null && !si.Sale.IsCancelled);

        var totalSoldQuantity = await baseSalesQuery.SumAsync(si => (decimal?)si.Quantity) ?? 0m;
        var totalSoldRevenue = await baseSalesQuery.SumAsync(si => (decimal?)si.LineTotal) ?? 0m;
        var totalReceipts = await baseSalesQuery.Select(si => si.SaleId).Distinct().CountAsync();

        ViewBag.TotalSoldQuantity = totalSoldQuantity;
        ViewBag.TotalSoldRevenue = totalSoldRevenue;
        ViewBag.TotalReceipts = totalReceipts;
        ViewBag.From = from;
        ViewBag.ReturnUrl = returnUrl;

        return View(product);
    }

    [HttpGet]
    public async Task<IActionResult> GetSalesStats(int id, string period = "all", string? date = null, string? month = null)
    {
        var query = _context.SaleItems
            .AsNoTracking()
            .Where(si => si.ProductId == id && si.Sale != null && !si.Sale.IsCancelled);

        string filterLabel = "Tüm Zamanlar";
        var today = DateTime.Today;

        if (period == "today")
        {
            var tomorrow = today.AddDays(1);
            query = query.Where(si => si.Sale!.SaleDate >= today && si.Sale!.SaleDate < tomorrow);
            filterLabel = $"Bugün ({today:dd.MM.yyyy})";
        }
        else if (period == "month")
        {
            var monthStart = new DateTime(today.Year, today.Month, 1);
            var nextMonthStart = monthStart.AddMonths(1);
            query = query.Where(si => si.Sale!.SaleDate >= monthStart && si.Sale!.SaleDate < nextMonthStart);
            filterLabel = $"Bu Ay ({monthStart:MMMM yyyy})";
        }
        else if (period == "custom_day" && !string.IsNullOrWhiteSpace(date) && DateTime.TryParse(date, out var parsedDate))
        {
            var dayStart = parsedDate.Date;
            var dayEnd = dayStart.AddDays(1);
            query = query.Where(si => si.Sale!.SaleDate >= dayStart && si.Sale!.SaleDate < dayEnd);
            filterLabel = $"Gün: {dayStart:dd.MM.yyyy}";
        }
        else if (period == "custom_month" && !string.IsNullOrWhiteSpace(month))
        {
            var parts = month.Split('-');
            if (parts.Length == 2 && int.TryParse(parts[0], out int year) && int.TryParse(parts[1], out int m) && m >= 1 && m <= 12)
            {
                var mStart = new DateTime(year, m, 1);
                var mEnd = mStart.AddMonths(1);
                query = query.Where(si => si.Sale!.SaleDate >= mStart && si.Sale!.SaleDate < mEnd);
                filterLabel = $"Ay: {mStart:MMMM yyyy}";
            }
        }

        var totalQty = await query.SumAsync(si => (decimal?)si.Quantity) ?? 0m;
        var totalRev = await query.SumAsync(si => (decimal?)si.LineTotal) ?? 0m;
        var receiptCount = await query.Select(si => si.SaleId).Distinct().CountAsync();

        return Json(new
        {
            success = true,
            quantity = totalQty,
            quantityFormatted = totalQty.ToString("0.###"),
            revenue = totalRev,
            revenueFormatted = totalRev.ToString("N2", new System.Globalization.CultureInfo("tr-TR")),
            receiptCount = receiptCount,
            filterLabel = filterLabel
        });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var product = await _context.Products.FindAsync(id);
        if (product == null)
        {
            return NotFound();
        }

        await PopulateCategoriesDropDownAsync(product.CategoryId);
        return View(product);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, Product model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        model.Barcode = model.Barcode?.Trim() ?? string.Empty;
        model.Name = model.Name?.Trim() ?? string.Empty;
        model.Unit = model.Unit?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(model.Barcode))
        {
            ModelState.AddModelError(nameof(model.Barcode), "Barkod numarası zorunludur.");
        }
        else if (!Regex.IsMatch(model.Barcode, @"^\d{6,14}$"))
        {
            ModelState.AddModelError(nameof(model.Barcode), "Barkod numarası 6 ile 14 hane arasında ve yalnızca rakamlardan oluşmalıdır.");
        }
        else if (await _context.Products.AnyAsync(p => p.Barcode == model.Barcode && p.Id != id))
        {
            ModelState.AddModelError(nameof(model.Barcode), "Bu barkod numarası başka bir üründe kullanılıyor!");
        }

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            ModelState.AddModelError(nameof(model.Name), "Ürün adı zorunludur.");
        }

        if (model.CategoryId <= 0)
        {
            ModelState.AddModelError(nameof(model.CategoryId), "Lütfen geçerli bir reyon / kategori seçiniz.");
        }

        if (string.IsNullOrWhiteSpace(model.Unit))
        {
            ModelState.AddModelError(nameof(model.Unit), "Lütfen ürün birimini seçiniz.");
        }

        if (model.SalePrice <= 0)
        {
            ModelState.AddModelError(nameof(model.SalePrice), "Perakende satış fiyatı 0'dan büyük olmalıdır.");
        }

        if (model.PurchasePrice < 0)
        {
            ModelState.AddModelError(nameof(model.PurchasePrice), "Birim alış maliyeti 0 veya daha büyük olmalıdır.");
        }

        if (model.StockQuantity < 0)
        {
            ModelState.AddModelError(nameof(model.StockQuantity), "Stok miktarı 0 veya daha büyük olmalıdır.");
        }

        if (model.CriticalStockLevel <= 0)
        {
            ModelState.AddModelError(nameof(model.CriticalStockLevel), "Kritik stok uyarı sınırı 0'dan büyük olmalıdır.");
        }

        // Kural: Stoğu 0 olan ürün otomatik pasife alınır
        if (model.StockQuantity <= 0)
        {
            model.IsActive = false;
        }

        if (!ModelState.IsValid)
        {
            await PopulateCategoriesDropDownAsync(model.CategoryId);
            return View(model);
        }

        var existing = await _context.Products.FindAsync(id);
        if (existing == null)
        {
            return NotFound();
        }

        var oldStock = existing.StockQuantity;

        existing.Barcode = model.Barcode;
        existing.Name = model.Name;
        existing.CategoryId = model.CategoryId;
        existing.PurchasePrice = Math.Round(Math.Max(0m, model.PurchasePrice), 2);
        existing.SalePrice = Math.Round(Math.Max(0m, model.SalePrice), 2);
        existing.TaxRate = model.TaxRate;
        existing.StockQuantity = Math.Round(Math.Max(0m, model.StockQuantity), 3);
        existing.CriticalStockLevel = Math.Round(Math.Max(0.001m, model.CriticalStockLevel), 3);
        existing.Unit = model.Unit;
        existing.IsWeighable = model.IsWeighable;

        // Kural: Stoğu 0 olan ürün otomatik pasife alınır
        if (existing.StockQuantity <= 0)
        {
            existing.IsActive = false;
        }
        else
        {
            existing.IsActive = model.IsActive;
        }
        existing.UpdatedAt = DateTime.Now;

        // Eğer düzenleme ekranından stok miktarı değiştirildiyse hareket kaydı oluştur
        if (oldStock != existing.StockQuantity)
        {
            var diff = Math.Round(Math.Abs(existing.StockQuantity - oldStock), 3);
            _context.StockMovements.Add(new StockMovement
            {
                ProductId = existing.Id,
                MovementType = StockMovementType.Adjustment,
                Quantity = diff,
                PreviousStock = oldStock,
                NewStock = existing.StockQuantity,
                UnitCost = existing.PurchasePrice,
                Note = $"Ürün düzenleme ekranından stok düzeltildi ({oldStock:0.###} -> {existing.StockQuantity:0.###})",
                AppUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
            });
        }

        await _context.SaveChangesAsync();

        if (existing.StockQuantity <= 0)
        {
            TempData["Success"] = $"'{existing.Name}' güncellendi. Stoğu 0 olduğu için ürün otomatik olarak Pasife alındı.";
        }
        else
        {
            TempData["Success"] = $"'{existing.Name}' ürün bilgileri ve fiyatları güncellendi.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var product = await _context.Products.FindAsync(id);
        if (product == null)
        {
            return NotFound();
        }

        // Kural: Pasif ürünün stoğu 0 ise aktif yapılamaz
        if (!product.IsActive && product.StockQuantity <= 0)
        {
            TempData["Error"] = $"'{product.Name}' ürününün mevcut stoğu 0 olduğu için aktif (satışta) yapılamaz! Lütfen önce Stok Yönetimi ekranından mal alımı / stok girişi yapınız.";
            return RedirectToAction(nameof(Index));
        }

        product.IsActive = !product.IsActive;
        product.UpdatedAt = DateTime.Now;
        await _context.SaveChangesAsync();

        TempData["Success"] = $"'{product.Name}' durumu {(product.IsActive ? "Aktif" : "Pasif")} olarak değiştirildi.";
        return RedirectToAction(nameof(Index));
    }

    private async Task PopulateCategoriesDropDownAsync(object? selectedCategory = null)
    {
        var categories = await _context.Categories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .ToListAsync();

        ViewBag.Categories = new SelectList(categories, "Id", "Name", selectedCategory);
    }
}

