using System.Globalization;
using System.Security.Claims;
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
public class StockController : Controller
{
    private readonly AppDbContext _context;

    public StockController(AppDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index(int? productId = null)
    {
        var products = await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.IsActive)
            .OrderBy(p => p.Name)
            .ToListAsync();

        ViewBag.Products = products;
        ViewBag.SelectedProductId = productId;

        ViewBag.CriticalProducts = products
            .Where(p => p.StockQuantity <= p.CriticalStockLevel)
            .OrderBy(p => p.StockQuantity)
            .ToList();

        ViewBag.RecentMovements = await _context.StockMovements
            .AsNoTracking()
            .Include(sm => sm.Product)
            .Include(sm => sm.AppUser)
            .OrderByDescending(sm => sm.CreatedAt)
            .Take(10)
            .ToListAsync();

        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMovement(
        int productId,
        StockMovementType movementType,
        decimal quantity,
        decimal? unitCost,
        string? note)
    {
        quantity = Math.Round(quantity, 3);

        if (movementType != StockMovementType.Adjustment && quantity <= 0)
        {
            TempData["Error"] = "İşlem miktarı 0'dan büyük olmalıdır.";
            return RedirectToAction(nameof(Index), new { productId });
        }

        if (movementType == StockMovementType.Adjustment && quantity < 0)
        {
            TempData["Error"] = "Sayım düzeltme miktarı 0 veya daha büyük olmalıdır.";
            return RedirectToAction(nameof(Index), new { productId });
        }

        var product = await _context.Products.FindAsync(productId);
        if (product == null)
        {
            TempData["Error"] = "Ürün bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        decimal previousStock = product.StockQuantity;
        decimal newStock = previousStock;

        switch (movementType)
        {
            case StockMovementType.Purchase:
            case StockMovementType.Return:
                newStock = Math.Round(previousStock + quantity, 3);
                break;

            case StockMovementType.Waste:
            case StockMovementType.Sale:
                if (previousStock < quantity)
                {
                    TempData["Error"] = $"Yetersiz stok! '{product.Name}' için mevcut stok {previousStock:0.###} {product.Unit}.";
                    return RedirectToAction(nameof(Index), new { productId });
                }
                newStock = Math.Round(previousStock - quantity, 3);
                break;

            case StockMovementType.Adjustment:
                // Sayım düzeltmede girilen miktar doğrudan yeni gerçek stok kabul edilir
                newStock = quantity;
                break;
        }

        // Formdan gelen birim maliyeti güvenli ayrıştır (nokta/virgül ve binlik ayracı çakışmasını önler)
        decimal? effectiveUnitCost = unitCost;
        if (Request.HasFormContentType && Request.Form.ContainsKey("unitCost"))
        {
            var raw = Request.Form["unitCost"].ToString();
            if (!string.IsNullOrWhiteSpace(raw))
            {
                var str = raw.Trim().Replace("₺", "").Replace("TL", "").Replace("tl", "").Trim();
                if (str.Contains('.') && str.Contains(','))
                {
                    str = str.IndexOf('.') < str.IndexOf(',') ? str.Replace(".", "").Replace(',', '.') : str.Replace(",", "");
                }
                else if (str.Contains(','))
                {
                    str = str.Replace(',', '.');
                }

                if (decimal.TryParse(str, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
                {
                    effectiveUnitCost = Math.Round(parsed, 2);
                }
            }
        }

        // Yalnızca Mal Alımında (Purchase) faturadan gelen yeni maliyet baz alınır;
        // Diğer hareketlerde (İade, Zayi, Sayım) ürünün mevcut maliyeti korunur.
        decimal effectiveCost = (movementType == StockMovementType.Purchase && effectiveUnitCost.HasValue && effectiveUnitCost.Value > 0)
            ? effectiveUnitCost.Value
            : product.PurchasePrice;

        string costMessage = "";
        if (movementType == StockMovementType.Purchase && effectiveUnitCost.HasValue && effectiveUnitCost.Value > 0)
        {
            decimal oldCost = product.PurchasePrice;
            if (previousStock > 0 && oldCost > 0)
            {
                // Ağırlıklı Ortalama Maliyet = (Eski Stok x Eski Maliyet + Yeni Alım x Yeni Maliyet) / Yeni Toplam Stok
                decimal totalValue = (previousStock * oldCost) + (quantity * effectiveUnitCost.Value);
                product.PurchasePrice = Math.Round(totalValue / newStock, 2);
                costMessage = $" | Ort. Maliyet: {oldCost:N2} ₺ -> {product.PurchasePrice:N2} ₺";
            }
            else
            {
                // Elde hiç stok yoksa veya eski maliyet 0 ise doğrudan yeni fatura maliyeti geçerlidir
                product.PurchasePrice = effectiveUnitCost.Value;
                costMessage = $" | Birim Maliyet: {product.PurchasePrice:N2} ₺";
            }
        }

        product.StockQuantity = newStock;
        string activeStatusNote = "";
        if (newStock <= 0)
        {
            if (product.IsActive)
            {
                product.IsActive = false;
                activeStatusNote = " | Stok sıfırlandığı için ürün otomatik olarak Pasife alındı";
            }
        }
        else if (previousStock <= 0 && newStock > 0 && !product.IsActive)
        {
            product.IsActive = true;
            activeStatusNote = " | Yeni stok girişiyle ürün otomatik olarak Aktife alındı";
        }
        product.UpdatedAt = DateTime.Now;

        var movement = new StockMovement
        {
            ProductId = product.Id,
            MovementType = movementType,
            Quantity = movementType == StockMovementType.Adjustment ? Math.Abs(newStock - previousStock) : quantity,
            PreviousStock = previousStock,
            NewStock = newStock,
            UnitCost = effectiveCost, // Harekete faturadaki gerçek alım maliyeti işlenir
            Note = string.IsNullOrWhiteSpace(note) ? "Manuel stok işlemi" : note.Trim(),
            AppUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
        };

        _context.StockMovements.Add(movement);
        await _context.SaveChangesAsync();

        TempData["Success"] = $"'{product.Name}' stoğu güncellendi ({previousStock:0.###} -> {newStock:0.###} {product.Unit}){costMessage}{activeStatusNote}.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Movements(int? productId, StockMovementType? movementType, int page = 1)
    {
        var query = _context.StockMovements
            .AsNoTracking()
            .Include(sm => sm.Product)
            .Include(sm => sm.AppUser)
            .AsQueryable();

        if (productId.HasValue && productId.Value > 0)
        {
            query = query.Where(sm => sm.ProductId == productId.Value);
        }

        if (movementType.HasValue)
        {
            query = query.Where(sm => sm.MovementType == movementType.Value);
        }

        var orderedQuery = query.OrderByDescending(sm => sm.CreatedAt);
        var pagedMovements = await PagedResult<StockMovement>.CreateAsync(orderedQuery, page, pageSize: 10);

        var products = await _context.Products
            .AsNoTracking()
            .OrderBy(p => p.Name)
            .Select(p => new { p.Id, Display = p.Barcode + " - " + p.Name })
            .ToListAsync();

        ViewBag.Products = new SelectList(products, "Id", "Display", productId);
        ViewBag.SelectedProductId = productId;
        ViewBag.SelectedMovementType = movementType;

        return View(pagedMovements);
    }
}

