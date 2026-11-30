using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Models.Enums;
using SepetMarket.Models.ViewModels;

namespace SepetMarket.Controllers;

[Authorize(Roles = AppRoles.CompanyManagers)]
public class FinanceController : Controller
{
    private readonly AppDbContext _context;

    public FinanceController(AppDbContext context)
    {
        _context = context;
    }

    // Mali Raporlar & Detaylı Z-Raporu
    [HttpGet]
    public async Task<IActionResult> Index(
        string? period,
        DateTime? startDate,
        DateTime? endDate)
    {
        var today = DateTime.Today;
        DateTime? rangeStart = null;
        DateTime? rangeEndExclusive = null;
        string activePeriod = string.IsNullOrWhiteSpace(period) ? "month" : period.Trim().ToLowerInvariant();
        string periodLabel;

        if (startDate.HasValue || endDate.HasValue)
        {
            activePeriod = "custom";
            rangeStart = startDate?.Date;
            rangeEndExclusive = endDate?.Date.AddDays(1);
            var sTxt = startDate?.ToString("dd.MM.yyyy") ?? "Başlangıç";
            var eTxt = endDate?.ToString("dd.MM.yyyy") ?? "Bugün";
            periodLabel = $"{sTxt} – {eTxt}";
        }
        else
        {
            switch (activePeriod)
            {
                case "today":
                    rangeStart = today;
                    rangeEndExclusive = today.AddDays(1);
                    periodLabel = $"Bugün ({today:dd.MM.yyyy})";
                    break;
                case "week":
                    // Pazartesi başlangıçlı bu hafta
                    int diff = (7 + (today.DayOfWeek - DayOfWeek.Monday)) % 7;
                    rangeStart = today.AddDays(-diff);
                    rangeEndExclusive = today.AddDays(1);
                    periodLabel = $"Bu Hafta ({rangeStart.Value:dd.MM} – {today:dd.MM.yyyy})";
                    break;
                case "year":
                    rangeStart = new DateTime(today.Year, 1, 1);
                    rangeEndExclusive = today.AddDays(1);
                    periodLabel = $"Bu Yıl ({today.Year})";
                    break;
                case "all":
                    periodLabel = "Tüm Zamanlar";
                    break;
                default:
                    activePeriod = "month";
                    rangeStart = new DateTime(today.Year, today.Month, 1);
                    rangeEndExclusive = today.AddDays(1);
                    periodLabel = $"Bu Ay ({today:MMMM yyyy})";
                    break;
            }
        }

        // 1. Satışlar Sorgusu
        var salesQuery = _context.Sales
            .AsNoTracking()
            .Include(s => s.SaleItems)
                .ThenInclude(si => si.Product)
                    .ThenInclude(p => p!.Category)
            .Include(s => s.AppUser)
            .AsQueryable();

        if (rangeStart.HasValue)
            salesQuery = salesQuery.Where(s => s.SaleDate >= rangeStart.Value);
        if (rangeEndExclusive.HasValue)
            salesQuery = salesQuery.Where(s => s.SaleDate < rangeEndExclusive.Value);

        var allSales = await salesQuery.ToListAsync();
        var activeSales = allSales.Where(s => !s.IsCancelled).ToList();
        var cancelledSales = allSales.Where(s => s.IsCancelled).ToList();

        // 2. Giderler Sorgusu
        var expensesQuery = _context.Expenses
            .AsNoTracking()
            .Where(e => e.IsActive)
            .AsQueryable();

        if (rangeStart.HasValue)
            expensesQuery = expensesQuery.Where(e => e.ExpenseDate >= rangeStart.Value);
        if (rangeEndExclusive.HasValue)
            expensesQuery = expensesQuery.Where(e => e.ExpenseDate < rangeEndExclusive.Value);

        var periodExpenses = await expensesQuery.ToListAsync();

        // 3. Ana Finansal KPI Hesaplamaları
        decimal totalSubTotal = activeSales.Sum(s => s.SubTotal);
        decimal totalDiscounts = activeSales.Sum(s => s.DiscountAmount);
        decimal totalRevenue = activeSales.Sum(s => s.TotalAmount);

        var activeSaleItems = activeSales.SelectMany(s => s.SaleItems).ToList();
        decimal totalCogs = Math.Round(activeSaleItems.Sum(si => si.UnitCost * si.Quantity), 2);
        decimal grossProfit = Math.Round(totalRevenue - totalCogs, 2);
        decimal grossMargin = totalRevenue > 0 ? Math.Round((grossProfit / totalRevenue) * 100m, 1) : 0m;

        decimal totalExpenses = periodExpenses.Sum(e => e.Amount);
        decimal netProfit = Math.Round(grossProfit - totalExpenses, 2);
        decimal netMargin = totalRevenue > 0 ? Math.Round((netProfit / totalRevenue) * 100m, 1) : 0m;

        int activeCount = activeSales.Count;
        decimal avgBasket = activeCount > 0 ? Math.Round(totalRevenue / activeCount, 2) : 0m;

        int cancelledCount = cancelledSales.Count;
        decimal cancelledAmount = cancelledSales.Sum(s => s.TotalAmount);
        decimal returnRate = allSales.Count > 0
            ? Math.Round((cancelledCount / (decimal)allSales.Count) * 100m, 1)
            : 0m;

        // 4. Ödeme Kanalları Kırılımı
        decimal cashTotal = activeSales.Where(s => s.PaymentMethod == PaymentMethod.Cash).Sum(s => s.TotalAmount);
        decimal cardTotal = activeSales.Where(s => s.PaymentMethod == PaymentMethod.CreditCard).Sum(s => s.TotalAmount);
        decimal mealTotal = activeSales.Where(s => s.PaymentMethod == PaymentMethod.MealCard).Sum(s => s.TotalAmount);
        decimal creditTotal = activeSales.Where(s => s.PaymentMethod == PaymentMethod.CreditAccount).Sum(s => s.TotalAmount);
        decimal splitTotal = activeSales.Where(s => s.PaymentMethod == PaymentMethod.Split).Sum(s => s.TotalAmount);

        // 5. KDV Kırılımı (Z-Raporu Standardı — Satış kalemleri üzerinden indirim oranıyla orantılı)
        var taxBreakdowns = activeSaleItems
            .GroupBy(si => si.TaxRate)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                decimal gross = Math.Round(g.Sum(x => x.LineTotal), 2);
                decimal netBase = g.Key > 0 ? Math.Round(gross / (1m + (g.Key / 100m)), 2) : gross;
                decimal taxAmt = Math.Round(gross - netBase, 2);
                return new TaxBreakdownItem
                {
                    TaxRate = g.Key,
                    NetBaseAmount = netBase,
                    TaxAmount = taxAmt,
                    GrossAmount = gross
                };
            })
            .ToList();
        decimal totalTaxAmount = taxBreakdowns.Sum(t => t.TaxAmount);

        // 6. En Çok Satan Ürünler (Top 10)
        var topSelling = activeSaleItems
            .GroupBy(si => new { si.ProductId, IsMisc = si.Barcode == "MUHTELIF" || si.Product?.Barcode == "9999999999999" })
            .Select(g =>
            {
                var first = g.First();
                decimal rev = Math.Round(g.Sum(x => x.LineTotal), 2);
                decimal cost = Math.Round(g.Sum(x => x.UnitCost * x.Quantity), 2);
                return new ProductPerformanceItem
                {
                    ProductId = g.Key.ProductId,
                    ProductName = g.Key.IsMisc ? "Muhtelif (Barkodsuz) Ürünler" : (first.Product?.Name ?? first.ProductName),
                    Barcode = g.Key.IsMisc ? "MUHTELIF" : (first.Product?.Barcode ?? first.Barcode),
                    Unit = first.Product?.Unit ?? "Adet",
                    TotalQuantity = Math.Round(g.Sum(x => x.Quantity), 3),
                    TotalRevenue = rev,
                    TotalProfit = Math.Round(rev - cost, 2),
                    ReceiptCount = g.Select(x => x.SaleId).Distinct().Count(),
                    IsMisc = g.Key.IsMisc
                };
            })
            .OrderByDescending(x => x.TotalRevenue)
            .Take(10)
            .ToList();

        // 7. En Çok İade Edilen Ürünler (Top 10)
        var cancelledItems = cancelledSales.SelectMany(s => s.SaleItems).ToList();
        var mostReturned = cancelledItems
            .GroupBy(si => new { si.ProductId, IsMisc = si.Barcode == "MUHTELIF" || si.Product?.Barcode == "9999999999999" })
            .Select(g =>
            {
                var first = g.First();
                return new ProductReturnItem
                {
                    ProductId = g.Key.ProductId,
                    ProductName = g.Key.IsMisc ? "Muhtelif (Barkodsuz) Ürünler" : (first.Product?.Name ?? first.ProductName),
                    Barcode = g.Key.IsMisc ? "MUHTELIF" : (first.Product?.Barcode ?? first.Barcode),
                    Unit = first.Product?.Unit ?? "Adet",
                    ReturnedQuantity = Math.Round(g.Sum(x => x.Quantity), 3),
                    ReturnedAmount = Math.Round(g.Sum(x => x.LineTotal), 2),
                    CancelledReceiptCount = g.Select(x => x.SaleId).Distinct().Count(),
                    IsMisc = g.Key.IsMisc
                };
            })
            .OrderByDescending(x => x.ReturnedAmount)
            .Take(10)
            .ToList();

        // 8. Kategori / Reyon Performansı
        decimal itemTotalRev = activeSaleItems.Sum(x => x.LineTotal);
        var categoryPerf = activeSaleItems
            .GroupBy(si => si.Product?.Category?.Name ?? "Muhtelif / Diğer")
            .Select(g =>
            {
                decimal rev = Math.Round(g.Sum(x => x.LineTotal), 2);
                decimal cost = Math.Round(g.Sum(x => x.UnitCost * x.Quantity), 2);
                return new CategoryPerformanceItem
                {
                    CategoryName = g.Key,
                    TotalQuantity = Math.Round(g.Sum(x => x.Quantity), 3),
                    TotalRevenue = rev,
                    TotalProfit = Math.Round(rev - cost, 2),
                    SharePercent = itemTotalRev > 0 ? Math.Round((rev / itemTotalRev) * 100m, 1) : 0m
                };
            })
            .OrderByDescending(x => x.TotalRevenue)
            .ToList();

        // 9. Gider Dağılımı
        var expenseBreakdowns = periodExpenses
            .GroupBy(e => e.Category)
            .Select(g =>
            {
                decimal tot = g.Sum(x => x.Amount);
                return new ExpenseBreakdownItem
                {
                    Category = g.Key,
                    CategoryName = GetCategoryDisplayName(g.Key),
                    Count = g.Count(),
                    TotalAmount = tot,
                    SharePercent = totalExpenses > 0 ? Math.Round((tot / totalExpenses) * 100m, 1) : 0m
                };
            })
            .OrderByDescending(x => x.TotalAmount)
            .ToList();

        // 10. Kasiyer Performansı
        var cashierPerf = allSales
            .GroupBy(s => s.AppUser?.FullName ?? s.AppUser?.UserName ?? "Kasiyer")
            .Select(g => new CashierPerformanceItem
            {
                CashierName = g.Key,
                SalesCount = g.Count(x => !x.IsCancelled),
                TotalRevenue = g.Where(x => !x.IsCancelled).Sum(x => x.TotalAmount),
                CancelledCount = g.Count(x => x.IsCancelled)
            })
            .OrderByDescending(x => x.TotalRevenue)
            .ToList();

        // 11. Günlük Gelir vs Gider Trend Grafiği
        var dailyTrend = new List<DailyFinancePoint>();
        DateTime trendStart;
        DateTime trendEnd;

        if (activePeriod == "today")
        {
            // Bugün seçiliyse saatlik 3'er saatlik dilimler
            for (int h = 0; h < 24; h += 3)
            {
                var hStart = today.AddHours(h);
                var hEnd = today.AddHours(h + 3);
                decimal hRev = activeSales.Where(s => s.SaleDate >= hStart && s.SaleDate < hEnd).Sum(s => s.TotalAmount);
                decimal hExp = h == 0 ? totalExpenses : 0m;
                dailyTrend.Add(new DailyFinancePoint
                {
                    Label = $"{h:00}:00",
                    Revenue = hRev,
                    Expenses = hExp,
                    NetProfit = hRev - hExp
                });
            }
        }
        else
        {
            if (rangeStart.HasValue && rangeEndExclusive.HasValue)
            {
                trendStart = rangeStart.Value.Date;
                trendEnd = rangeEndExclusive.Value.AddDays(-1).Date;
                if ((trendEnd - trendStart).TotalDays > 31)
                {
                    // Uzun dönemlerde (Yıl / Tümü) aylık gruplama
                    var months = activeSales.Select(s => new DateTime(s.SaleDate.Year, s.SaleDate.Month, 1))
                        .Concat(periodExpenses.Select(e => new DateTime(e.ExpenseDate.Year, e.ExpenseDate.Month, 1)))
                        .Distinct()
                        .OrderBy(d => d)
                        .ToList();

                    foreach (var m in months)
                    {
                        var mNext = m.AddMonths(1);
                        decimal mRev = activeSales.Where(s => s.SaleDate >= m && s.SaleDate < mNext).Sum(s => s.TotalAmount);
                        decimal mExp = periodExpenses.Where(e => e.ExpenseDate >= m && e.ExpenseDate < mNext).Sum(e => e.Amount);
                        dailyTrend.Add(new DailyFinancePoint
                        {
                            Label = m.ToString("MMM yyyy"),
                            Revenue = mRev,
                            Expenses = mExp,
                            NetProfit = mRev - mExp
                        });
                    }
                }
                else
                {
                    for (var d = trendStart; d <= trendEnd; d = d.AddDays(1))
                    {
                        var dNext = d.AddDays(1);
                        decimal dRev = activeSales.Where(s => s.SaleDate >= d && s.SaleDate < dNext).Sum(s => s.TotalAmount);
                        decimal dExp = periodExpenses.Where(e => e.ExpenseDate >= d && e.ExpenseDate < dNext).Sum(e => e.Amount);
                        dailyTrend.Add(new DailyFinancePoint
                        {
                            Label = d.ToString("dd.MM"),
                            Revenue = dRev,
                            Expenses = dExp,
                            NetProfit = dRev - dExp
                        });
                    }
                }
            }
            else
            {
                // Tüm Zamanlar -> Aylık gruplama
                var months = activeSales.Select(s => new DateTime(s.SaleDate.Year, s.SaleDate.Month, 1))
                    .Concat(periodExpenses.Select(e => new DateTime(e.ExpenseDate.Year, e.ExpenseDate.Month, 1)))
                    .Distinct()
                    .OrderBy(d => d)
                    .ToList();

                foreach (var m in months)
                {
                    var mNext = m.AddMonths(1);
                    decimal mRev = activeSales.Where(s => s.SaleDate >= m && s.SaleDate < mNext).Sum(s => s.TotalAmount);
                    decimal mExp = periodExpenses.Where(e => e.ExpenseDate >= m && e.ExpenseDate < mNext).Sum(e => e.Amount);
                    dailyTrend.Add(new DailyFinancePoint
                    {
                        Label = m.ToString("MMM yyyy"),
                        Revenue = mRev,
                        Expenses = mExp,
                        NetProfit = mRev - mExp
                    });
                }
            }
        }

        var vm = new FinanceReportViewModel
        {
            Period = activePeriod,
            PeriodLabel = periodLabel,
            StartDate = startDate,
            EndDate = endDate,
            TotalSubTotal = totalSubTotal,
            TotalDiscounts = totalDiscounts,
            TotalRevenue = totalRevenue,
            TotalTaxAmount = totalTaxAmount,
            TotalCostOfGoodsSold = totalCogs,
            GrossProfit = grossProfit,
            GrossMarginPercent = grossMargin,
            TotalExpenses = totalExpenses,
            ExpenseCount = periodExpenses.Count,
            NetProfit = netProfit,
            NetMarginPercent = netMargin,
            ActiveSalesCount = activeCount,
            AverageBasketAmount = avgBasket,
            CancelledSalesCount = cancelledCount,
            CancelledSalesAmount = cancelledAmount,
            ReturnRatePercent = returnRate,
            CashTotal = cashTotal,
            CardTotal = cardTotal,
            MealCardTotal = mealTotal,
            CreditAccountTotal = creditTotal,
            SplitTotal = splitTotal,
            TaxBreakdowns = taxBreakdowns,
            DailyTrend = dailyTrend,
            TopSellingProducts = topSelling,
            MostReturnedProducts = mostReturned,
            CategoryPerformances = categoryPerf,
            ExpenseBreakdowns = expenseBreakdowns,
            CashierPerformances = cashierPerf
        };

        return View(vm);
    }

    // Gider İşlemleri Listesi & Filtreleme
    [HttpGet]
    public async Task<IActionResult> Expenses(
        string? search,
        ExpenseCategory? category,
        DateTime? startDate,
        DateTime? endDate,
        int page = 1)
    {
        var baseQuery = _context.Expenses
            .AsNoTracking()
            .Include(e => e.AppUser)
            .Where(e => e.IsActive)
            .AsQueryable();

        // Genel dönem özetleri (Bugün & Bu Ay)
        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var nextMonthStart = monthStart.AddMonths(1);

        var todayTotal = await baseQuery
            .Where(e => e.ExpenseDate >= today && e.ExpenseDate < tomorrow)
            .SumAsync(e => (decimal?)e.Amount) ?? 0m;

        var thisMonthTotal = await baseQuery
            .Where(e => e.ExpenseDate >= monthStart && e.ExpenseDate < nextMonthStart)
            .SumAsync(e => (decimal?)e.Amount) ?? 0m;

        // Filtreli sorgu
        var query = baseQuery;

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(e => e.Title.Contains(term));
        }

        if (category.HasValue)
        {
            query = query.Where(e => e.Category == category.Value);
        }

        if (startDate.HasValue)
        {
            var start = startDate.Value.Date;
            query = query.Where(e => e.ExpenseDate >= start);
        }

        if (endDate.HasValue)
        {
            var endExclusive = endDate.Value.Date.AddDays(1);
            query = query.Where(e => e.ExpenseDate < endExclusive);
        }

        var filteredTotal = await query.SumAsync(e => (decimal?)e.Amount) ?? 0m;

        var topCat = await query
            .GroupBy(e => e.Category)
            .Select(g => new { Category = g.Key, Total = g.Sum(x => x.Amount) })
            .OrderByDescending(x => x.Total)
            .FirstOrDefaultAsync();

        var orderedQuery = query
            .OrderByDescending(e => e.ExpenseDate)
            .ThenByDescending(e => e.Id);

        var pagedExpenses = await PagedResult<Expense>.CreateAsync(orderedQuery, page, pageSize: 10);

        ViewBag.Search = search;
        ViewBag.Category = category;
        ViewBag.StartDate = startDate?.ToString("yyyy-MM-dd");
        ViewBag.EndDate = endDate?.ToString("yyyy-MM-dd");

        ViewBag.FilteredTotalAmount = filteredTotal;
        ViewBag.TodayTotalAmount = todayTotal;
        ViewBag.ThisMonthTotalAmount = thisMonthTotal;
        ViewBag.TopCategoryName = topCat != null ? GetCategoryDisplayName(topCat.Category) : "-";
        ViewBag.TopCategoryAmount = topCat?.Total ?? 0m;

        return View(pagedExpenses);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateExpense(
        string title,
        ExpenseCategory category,
        decimal amount,
        DateTime? expenseDate,
        string? description)
    {
        title = title?.Trim() ?? string.Empty;
        amount = Math.Round(amount, 2);

        if (string.IsNullOrWhiteSpace(title))
        {
            TempData["Error"] = "Gider başlığı zorunludur.";
            return RedirectToAction(nameof(Expenses));
        }

        if (title.Length > 150)
        {
            TempData["Error"] = "Gider başlığı en fazla 150 karakter olabilir.";
            return RedirectToAction(nameof(Expenses));
        }

        if (amount <= 0)
        {
            TempData["Error"] = "Gider tutarı 0'dan büyük olmalıdır.";
            return RedirectToAction(nameof(Expenses));
        }

        var expense = new Expense
        {
            Title = title,
            Category = category,
            Amount = amount,
            ExpenseDate = expenseDate?.Date ?? DateTime.Today,
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            AppUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            CreatedAt = DateTime.Now,
            IsActive = true
        };

        _context.Expenses.Add(expense);
        await _context.SaveChangesAsync();

        TempData["Success"] = $"'{expense.Title}' ({expense.Amount:N2} ₺) gider kaydı eklendi.";
        return RedirectToAction(nameof(Expenses));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditExpense(
        int id,
        string title,
        ExpenseCategory category,
        decimal amount,
        DateTime? expenseDate,
        string? description)
    {
        var expense = await _context.Expenses.FirstOrDefaultAsync(e => e.Id == id && e.IsActive);
        if (expense == null)
        {
            TempData["Error"] = "Düzenlenecek gider kaydı bulunamadı.";
            return RedirectToAction(nameof(Expenses));
        }

        title = title?.Trim() ?? string.Empty;
        amount = Math.Round(amount, 2);

        if (string.IsNullOrWhiteSpace(title))
        {
            TempData["Error"] = "Gider başlığı zorunludur.";
            return RedirectToAction(nameof(Expenses));
        }

        if (amount <= 0)
        {
            TempData["Error"] = "Gider tutarı 0'dan büyük olmalıdır.";
            return RedirectToAction(nameof(Expenses));
        }

        expense.Title = title.Length > 150 ? title[..150] : title;
        expense.Category = category;
        expense.Amount = amount;
        expense.ExpenseDate = expenseDate?.Date ?? expense.ExpenseDate;
        expense.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        expense.UpdatedAt = DateTime.Now;

        await _context.SaveChangesAsync();

        TempData["Success"] = $"'{expense.Title}' ({expense.Amount:N2} ₺) gider kaydı güncellendi.";
        return RedirectToAction(nameof(Expenses));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteExpense(int id)
    {
        var expense = await _context.Expenses.FirstOrDefaultAsync(e => e.Id == id && e.IsActive);
        if (expense == null)
        {
            TempData["Error"] = "Silinecek gider kaydı bulunamadı.";
            return RedirectToAction(nameof(Expenses));
        }

        expense.IsActive = false;
        expense.UpdatedAt = DateTime.Now;
        await _context.SaveChangesAsync();

        TempData["Success"] = $"'{expense.Title}' ({expense.Amount:N2} ₺) gider kaydı silindi.";
        return RedirectToAction(nameof(Expenses));
    }

    public static string GetCategoryDisplayName(ExpenseCategory category) => category switch
    {
        ExpenseCategory.SupplierPayment => "Toptancı / Mal Ödemesi",
        ExpenseCategory.Rent => "Kira Gideri",
        ExpenseCategory.Utility => "Fatura (Elektrik, Su, İnternet)",
        ExpenseCategory.Salary => "Personel Gideri",
        _ => "Diğer Mağaza Gideri"
    };
}
