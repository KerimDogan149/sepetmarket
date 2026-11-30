using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models;
using SepetMarket.Models.Enums;
using SepetMarket.Models.ViewModels;
using SepetMarket.Services;

namespace SepetMarket.Controllers;

[Authorize]
public class HomeController : Controller
{
    private readonly AppDbContext _context;
    private readonly ITenantService _tenantService;

    public HomeController(AppDbContext context, ITenantService tenantService)
    {
        _context = context;
        _tenantService = tenantService;
    }

    // Ana Menü (F1 - F8 Renkli Kutu Başlangıç Ekranı)
    public IActionResult Index()
    {
        if (_tenantService.IsSuperAdmin && !_tenantService.IsImpersonating)
        {
            return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
        }

        return View();
    }

    // Özet Panel (Günlük Ciro, 7 Günlük Trend, En Çok Satanlar, Kritik Stoklar ve Son Satışlar)
    public async Task<IActionResult> Dashboard()
    {
        if (_tenantService.IsSuperAdmin && !_tenantService.IsImpersonating)
        {
            return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
        }
        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);
        var yesterday = today.AddDays(-1);
        var sevenDaysAgo = today.AddDays(-6);

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var currentUser = !string.IsNullOrEmpty(userId)
            ? await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId)
            : null;
        var displayName = currentUser?.FullName ?? User.Identity?.Name ?? "Kullanıcı";

        // Son 7 günün satışları (bugün + dün + 7 günlük trend tek sorguda)
        var last7Sales = await _context.Sales
            .AsNoTracking()
            .Include(s => s.SaleItems)
                .ThenInclude(si => si.Product)
            .Where(s => s.SaleDate >= sevenDaysAgo && s.SaleDate < tomorrow)
            .ToListAsync();

        var todayAllSales = last7Sales.Where(s => s.SaleDate >= today && s.SaleDate < tomorrow).ToList();
        var todayActiveSales = todayAllSales.Where(s => !s.IsCancelled).ToList();
        var yesterdayActiveSales = last7Sales.Where(s => !s.IsCancelled && s.SaleDate >= yesterday && s.SaleDate < today).ToList();

        decimal todayRevenue = todayActiveSales.Sum(s => s.TotalAmount);
        decimal yesterdayRevenue = yesterdayActiveSales.Sum(s => s.TotalAmount);
        decimal? revChangePct = yesterdayRevenue > 0
            ? Math.Round(((todayRevenue - yesterdayRevenue) / yesterdayRevenue) * 100m, 1)
            : (todayRevenue > 0 ? 100m : (decimal?)null);

        var todaySaleItems = todayActiveSales.SelectMany(s => s.SaleItems).ToList();
        decimal todayCogs = Math.Round(todaySaleItems.Sum(si => si.UnitCost * si.Quantity), 2);
        decimal todayGrossProfit = Math.Round(todayRevenue - todayCogs, 2);

        decimal todayExpenses = await _context.Expenses
            .AsNoTracking()
            .Where(e => e.IsActive && e.ExpenseDate >= today && e.ExpenseDate < tomorrow)
            .SumAsync(e => (decimal?)e.Amount) ?? 0m;

        // Son 7 gün trend noktaları
        var trendPoints = new List<DashboardTrendPoint>();
        for (var d = sevenDaysAgo; d <= today; d = d.AddDays(1))
        {
            var dNext = d.AddDays(1);
            var daySales = last7Sales.Where(s => !s.IsCancelled && s.SaleDate >= d && s.SaleDate < dNext).ToList();
            trendPoints.Add(new DashboardTrendPoint
            {
                Label = d == today ? "Bugün" : d.ToString("dd.MM"),
                Revenue = daySales.Sum(s => s.TotalAmount),
                SalesCount = daySales.Count
            });
        }

        // Bugün en çok satan 10 ürün
        var todayTopProducts = todaySaleItems
            .GroupBy(si => new { si.ProductId, IsMisc = si.Barcode == "MUHTELIF" || si.Product?.Barcode == "9999999999999" })
            .Select(g =>
            {
                var first = g.First();
                return new DashboardTopProductItem
                {
                    ProductId = g.Key.ProductId,
                    Name = g.Key.IsMisc ? "Muhtelif Ürünler" : (first.Product?.Name ?? first.ProductName),
                    Unit = first.Product?.Unit ?? "Adet",
                    Quantity = Math.Round(g.Sum(x => x.Quantity), 3),
                    Revenue = Math.Round(g.Sum(x => x.LineTotal), 2),
                    IsMisc = g.Key.IsMisc
                };
            })
            .OrderByDescending(x => x.Revenue)
            .Take(10)
            .ToList();

        // Ürün, kritik stok & cari özetleri
        var criticalProductsQuery = _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.IsActive && p.StockQuantity <= p.CriticalStockLevel);

        var totalCreditReceivable = await _context.Customers
            .AsNoTracking()
            .Where(c => c.IsActive && c.CurrentDebt > 0)
            .SumAsync(c => (decimal?)c.CurrentDebt) ?? 0m;

        var debtorCount = await _context.Customers
            .AsNoTracking()
            .CountAsync(c => c.IsActive && c.CurrentDebt > 0);

        var model = new DashboardViewModel
        {
            UserDisplayName = displayName,
            TodaySalesCount = todayActiveSales.Count,
            TodayCancelledCount = todayAllSales.Count(s => s.IsCancelled),
            TodayRevenue = todayRevenue,
            YesterdayRevenue = yesterdayRevenue,
            RevenueChangePercent = revChangePct,
            TodayAverageBasket = todayActiveSales.Count > 0 ? Math.Round(todayRevenue / todayActiveSales.Count, 2) : 0m,
            TodayGrossProfit = todayGrossProfit,
            TodayExpenses = todayExpenses,
            TodayCashTotal = todayActiveSales.Where(s => s.PaymentMethod == PaymentMethod.Cash).Sum(s => s.TotalAmount),
            TodayCardTotal = todayActiveSales.Where(s => s.PaymentMethod == PaymentMethod.CreditCard).Sum(s => s.TotalAmount),
            TodayMealCardTotal = todayActiveSales.Where(s => s.PaymentMethod == PaymentMethod.MealCard).Sum(s => s.TotalAmount),
            TodayCreditAccountTotal = todayActiveSales.Where(s => s.PaymentMethod == PaymentMethod.CreditAccount).Sum(s => s.TotalAmount),
            TodaySplitTotal = todayActiveSales.Where(s => s.PaymentMethod == PaymentMethod.Split).Sum(s => s.TotalAmount),
            TotalActiveProducts = await _context.Products.CountAsync(p => p.IsActive),
            WeighableProductsCount = await _context.Products.CountAsync(p => p.IsActive && p.IsWeighable),
            CriticalStockCount = await criticalProductsQuery.CountAsync(),
            TotalCreditReceivable = totalCreditReceivable,
            DebtorCustomerCount = debtorCount,
            Last7DaysTrend = trendPoints,
            TodayTopProducts = todayTopProducts,
            CriticalStockProducts = await criticalProductsQuery
                .OrderBy(p => p.StockQuantity)
                .Take(10)
                .ToListAsync(),
            RecentSales = await _context.Sales
                .AsNoTracking()
                .Include(s => s.AppUser)
                .OrderByDescending(s => s.SaleDate)
                .Take(10)
                .ToListAsync()
        };

        return View(model);
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
