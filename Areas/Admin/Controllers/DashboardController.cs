using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Areas.Admin.Models;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Services;

namespace SepetMarket.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = AppRoles.PlatformAdmins)]
public class DashboardController : Controller
{
    private readonly AppDbContext _context;
    private readonly ITenantService _tenantService;

    public DashboardController(AppDbContext context, ITenantService tenantService)
    {
        _context = context;
        _tenantService = tenantService;
    }

    public async Task<IActionResult> Index()
    {
        if (_tenantService.IsImpersonating)
        {
            _tenantService.ClearImpersonatedCompany();
        }

        // Abonelik süresi dolmuş mağazaları anlık olarak pasife çek
        await SubscriptionExpiryService.SyncExpiredCompaniesAsync(_context);

        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);
        var sevenDaysAgo = today.AddDays(-7);
        var fourteenDaysAgo = today.AddDays(-14);
        var expiringThreshold = today.AddDays(14);

        var companies = await _context.Companies
            .AsNoTracking()
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync();

        // Kullanıcı istatistikleri (CompanyId bazlı tek sorgu)
        var userStats = await _context.Users
            .AsNoTracking()
            .Where(u => u.CompanyId != null)
            .GroupBy(u => u.CompanyId!.Value)
            .Select(g => new { CompanyId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CompanyId, x => x.Count);

        // Seçenek A: SuperAdmin oturumunda Kurucu (SystemOwner) hesapları kullanıcı sayımlarından gizlenir
        var isSystemOwner = _tenantService.IsSystemOwner;
        var visibleUsersQuery = _context.Users.AsNoTracking().AsQueryable();
        if (!isSystemOwner)
        {
            var ownerIds = await (
                from ur in _context.UserRoles.AsNoTracking()
                join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where r.Name == AppRoles.SystemOwner
                select ur.UserId
            ).ToListAsync();

            if (ownerIds.Count > 0)
            {
                visibleUsersQuery = visibleUsersQuery.Where(u => !ownerIds.Contains(u.Id));
            }
        }

        var totalUsers = await visibleUsersQuery.CountAsync();
        var activeUsers = await visibleUsersQuery.CountAsync(u => u.IsActive);

        // Ürün kapasitesi (finansal veri içermez)
        var productCounts = await _context.Products
            .IgnoreQueryFilters()
            .AsNoTracking()
            .GroupBy(p => p.CompanyId)
            .Select(g => new { CompanyId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CompanyId, x => x.Count);

        // Kullanım / aktivite metrikleri (ciro tutarı olmadan sadece işlem adedi ve son işlem zamanı)
        var activityStats = await _context.Sales
            .IgnoreQueryFilters()
            .AsNoTracking()
            .GroupBy(s => s.CompanyId)
            .Select(g => new
            {
                CompanyId = g.Key,
                TotalCount = g.Count(),
                TodayCount = g.Count(s => s.SaleDate >= today && s.SaleDate < tomorrow),
                LastActivityAt = (DateTime?)g.Max(s => s.SaleDate)
            })
            .ToDictionaryAsync(x => x.CompanyId);

        var companySummaries = companies.Select(c =>
        {
            userStats.TryGetValue(c.Id, out var uCount);
            productCounts.TryGetValue(c.Id, out var pCount);
            activityStats.TryGetValue(c.Id, out var aStat);

            return new AdminCompanySummaryItem
            {
                Id = c.Id,
                Name = c.Name,
                Code = c.Code,
                Phone = c.Phone,
                City = c.City,
                District = c.District,
                IsActive = c.IsActive,
                CreatedAt = c.CreatedAt,
                SubscriptionStartDate = c.SubscriptionStartDate,
                SubscriptionEndDate = c.SubscriptionEndDate,
                IsTrial = c.IsTrial,
                UserCount = uCount,
                ProductCount = pCount,
                TransactionCount = aStat?.TotalCount ?? 0,
                TodayTransactionCount = aStat?.TodayCount ?? 0,
                LastActivityAt = aStat?.LastActivityAt
            };
        }).ToList();

        var vm = new AdminDashboardViewModel
        {
            TotalCompanies = companies.Count,
            ActiveCompanies = companies.Count(c => c.IsActive),
            PassiveCompanies = companies.Count(c => !c.IsActive),
            TrialCompanies = companies.Count(c => c.IsTrial),
            ExpiredCompanies = companies.Count(c => c.SubscriptionEndDate.HasValue && c.SubscriptionEndDate.Value.Date < today),
            ExpiringSoonCompanies = companies.Count(c => c.SubscriptionEndDate.HasValue && c.SubscriptionEndDate.Value.Date >= today && c.SubscriptionEndDate.Value.Date <= expiringThreshold),
            TotalUsers = totalUsers,
            ActiveUsers = activeUsers,
            TotalProducts = productCounts.Values.Sum(),
            ActiveCompaniesToday = companySummaries.Count(c => c.TodayTransactionCount > 0),
            ActiveCompaniesLast7Days = companySummaries.Count(c => c.LastActivityAt.HasValue && c.LastActivityAt.Value >= sevenDaysAgo),
            InactiveCompanies14Days = companySummaries.Count(c => c.IsActive && (!c.LastActivityAt.HasValue || c.LastActivityAt.Value < fourteenDaysAgo)),
            TodayTotalTransactionCount = companySummaries.Sum(c => c.TodayTransactionCount),
            MostActiveCompanies = companySummaries
                .OrderByDescending(c => c.LastActivityAt ?? DateTime.MinValue)
                .ThenByDescending(c => c.ProductCount)
                .Take(10)
                .ToList(),
            RecentCompanies = companySummaries
                .OrderByDescending(c => c.CreatedAt)
                .Take(5)
                .ToList(),
            AttentionCompanies = companySummaries
                .Where(c => !c.IsActive || (c.SubscriptionEndDate.HasValue && c.SubscriptionEndDate.Value.Date <= expiringThreshold))
                .OrderBy(c => c.IsActive)
                .ThenBy(c => c.SubscriptionEndDate)
                .Take(5)
                .ToList()
        };

        return View(vm);
    }
}
