using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Models.Enums;
using SepetMarket.Models.ViewModels;

namespace SepetMarket.Controllers;

[Authorize]
public class SalesController : Controller
{
    private readonly AppDbContext _context;

    public SalesController(AppDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index(
        string? search,
        PaymentMethod? paymentMethod,
        string? status,
        DateTime? startDate,
        DateTime? endDate,
        int page = 1)
    {
        var query = _context.Sales
            .AsNoTracking()
            .Include(s => s.SaleItems)
            .Include(s => s.AppUser)
            .Include(s => s.Customer)
            .AsQueryable();

        // 1. Fiş No Arama Filtresi (Yalnızca Fiş Numarasına Göre Hızlı İndeksli Sorgulama)
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(s => s.ReceiptNo.Contains(term));
        }

        // 2. Ödeme Şekli Filtresi
        if (paymentMethod.HasValue)
        {
            query = query.Where(s => s.PaymentMethod == paymentMethod.Value);
        }

        // 3. Fiş Durumu Filtresi (active = Tamamlanan / Geçerli, cancelled = İade / İptal Edilen)
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (status.Equals("active", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(s => !s.IsCancelled);
            }
            else if (status.Equals("cancelled", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(s => s.IsCancelled);
            }
        }

        // 4. Tarih Aralığı Filtresi ve Doğrulaması
        if (startDate.HasValue && endDate.HasValue && startDate.Value.Date > endDate.Value.Date)
        {
            TempData["Error"] = "Başlangıç tarihi, bitiş tarihinden sonra olamaz!";
            startDate = null;
            endDate = null;
        }

        if (startDate.HasValue)
        {
            var start = startDate.Value.Date;
            query = query.Where(s => s.SaleDate >= start);
        }

        if (endDate.HasValue)
        {
            var endExclusive = endDate.Value.Date.AddDays(1);
            query = query.Where(s => s.SaleDate < endExclusive);
        }

        // Filtrelenmiş veri üzerinden üst KPI özetlerini hesapla
        var activeQuery = query.Where(s => !s.IsCancelled);
        var cancelledQuery = query.Where(s => s.IsCancelled);

        int activeCount = await activeQuery.CountAsync();
        int cancelledCount = await cancelledQuery.CountAsync();

        decimal totalActiveRevenue = activeCount > 0
            ? await activeQuery.SumAsync(s => s.TotalAmount)
            : 0m;

        decimal totalCancelledAmount = cancelledCount > 0
            ? await cancelledQuery.SumAsync(s => s.TotalAmount)
            : 0m;

        decimal totalCashAmount = activeCount > 0
            ? await activeQuery.SumAsync(s => s.CashPaid)
            : 0m;

        decimal totalCardAmount = activeCount > 0
            ? await activeQuery.SumAsync(s => s.CardPaid)
            : 0m;

        decimal totalCreditAmount = Math.Max(0m, totalActiveRevenue - totalCashAmount - totalCardAmount);

        var orderedQuery = query
            .OrderByDescending(s => s.SaleDate)
            .ThenByDescending(s => s.Id);

        var pagedSales = await PagedResult<Sale>.CreateAsync(orderedQuery, page, pageSize: 10);

        ViewBag.Search = search;
        ViewBag.PaymentMethod = paymentMethod;
        ViewBag.Status = status;
        ViewBag.StartDate = startDate?.ToString("yyyy-MM-dd");
        ViewBag.EndDate = endDate?.ToString("yyyy-MM-dd");

        ViewBag.ActiveCount = activeCount;
        ViewBag.CancelledCount = cancelledCount;
        ViewBag.TotalActiveRevenue = totalActiveRevenue;
        ViewBag.TotalCancelledAmount = totalCancelledAmount;
        ViewBag.TotalCashAmount = totalCashAmount;
        ViewBag.TotalCardAmount = totalCardAmount;
        ViewBag.TotalCreditAmount = totalCreditAmount;

        return View(pagedSales);
    }
}

