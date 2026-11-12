using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Data;
using SepetMarket.Models;
using SepetMarket.Models.ViewModels;

namespace SepetMarket.Controllers;

[Authorize]
public class HomeController : Controller
{
    private readonly AppDbContext _context;

    public HomeController(AppDbContext context)
    {
        _context = context;
    }

    // Ana Menü (F1 - F8 Renkli Kutu Başlangıç Ekranı)
    public IActionResult Index()
    {
        return View();
    }

    // Özet Panel (Günlük Ciro, Kritik Stoklar ve Son Satışlar)
    public async Task<IActionResult> Dashboard()
    {
        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);

        var todaySalesQuery = _context.Sales
            .AsNoTracking()
            .Where(s => !s.IsCancelled && s.SaleDate >= today && s.SaleDate < tomorrow);

        var criticalProductsQuery = _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.IsActive && p.StockQuantity <= p.CriticalStockLevel);

        var model = new DashboardViewModel
        {
            TodaySalesCount = await todaySalesQuery.CountAsync(),
            TodayRevenue = await todaySalesQuery.SumAsync(s => (decimal?)s.TotalAmount) ?? 0m,
            TodayCashTotal = await todaySalesQuery.SumAsync(s => (decimal?)s.CashPaid) ?? 0m,
            TodayCardTotal = await todaySalesQuery.SumAsync(s => (decimal?)s.CardPaid) ?? 0m,
            TotalActiveProducts = await _context.Products.CountAsync(p => p.IsActive),
            CriticalStockCount = await criticalProductsQuery.CountAsync(),
            CriticalStockProducts = await criticalProductsQuery
                .OrderBy(p => p.StockQuantity)
                .Take(6)
                .ToListAsync(),
            RecentSales = await _context.Sales
                .AsNoTracking()
                .Include(s => s.AppUser)
                .OrderByDescending(s => s.SaleDate)
                .Take(6)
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
