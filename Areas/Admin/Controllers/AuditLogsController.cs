using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Areas.Admin.Models;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Models.ViewModels;
using SepetMarket.Services;

namespace SepetMarket.Areas.Admin.Controllers;

/// <summary>
/// Değiştirilemez SuperAdmin & Sistem Denetim Kayıtları ekranı.
/// Yalnızca Sistem Kurucusu (SystemOwner) erişebilir; SuperAdmin (ortak) 403 alır.
/// </summary>
[Area("Admin")]
[Authorize(Roles = AppRoles.SystemOwner)]
public class AuditLogsController : Controller
{
    private readonly AppDbContext _context;
    private readonly ITenantService _tenantService;
    private readonly IAdminAuditService _auditService;

    public AuditLogsController(
        AppDbContext context,
        ITenantService tenantService,
        IAdminAuditService auditService)
    {
        _context = context;
        _tenantService = tenantService;
        _auditService = auditService;
    }

    public async Task<IActionResult> Index(
        string? search = null,
        string? actorUserId = null,
        string category = "all",
        string severity = "all",
        DateTime? startDate = null,
        DateTime? endDate = null,
        int page = 1)
    {
        if (_tenantService.IsImpersonating)
        {
            _tenantService.ClearImpersonatedCompany();
        }

        var now = DateTime.Now;
        var last24h = now.AddHours(-24);
        var last7d = now.AddDays(-7);

        // Üst KPI istatistikleri
        var totalLogCount = await _context.AdminAuditLogs.AsNoTracking().CountAsync();
        var last24HoursCount = await _context.AdminAuditLogs.AsNoTracking().CountAsync(a => a.CreatedAt >= last24h);
        var criticalCount = await _context.AdminAuditLogs.AsNoTracking().CountAsync(a => a.Severity == AuditSeverities.Critical);
        var impersonationCount = await _context.AdminAuditLogs.AsNoTracking()
            .CountAsync(a => a.Category == AuditCategories.Impersonation && a.Action == "ImpersonationStarted");
        var partnerLast7DaysCount = await _context.AdminAuditLogs.AsNoTracking()
            .CountAsync(a => a.ActorRole == AppRoles.SuperAdmin && a.CreatedAt >= last7d);

        // SHA-256 Zincir Bütünlük Doğrulaması
        var chainStatus = await _auditService.VerifyChainIntegrityAsync();

        // Filtre dropdown'ı için loglarda yer alan tüm yöneticiler
        var rawActors = await _context.AdminAuditLogs
            .AsNoTracking()
            .Select(a => new { a.ActorUserId, a.ActorName, a.ActorEmail, a.ActorRole })
            .Distinct()
            .ToListAsync();

        var actors = rawActors
            .GroupBy(a => a.ActorUserId)
            .Select(g =>
            {
                var first = g.First();
                return new AdminAuditActorOption
                {
                    UserId = first.ActorUserId,
                    DisplayName = $"{first.ActorName} ({first.ActorEmail})",
                    Role = first.ActorRole
                };
            })
            .OrderByDescending(a => a.Role == AppRoles.SuperAdmin)
            .ThenBy(a => a.DisplayName)
            .ToList();

        // Filtrelenmiş SQL sorgusu (sayfa başı 15 kayıt)
        var query = _context.AdminAuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(actorUserId) && actorUserId != "all")
        {
            query = query.Where(a => a.ActorUserId == actorUserId);
        }

        if (!string.IsNullOrWhiteSpace(category) && category != "all")
        {
            query = query.Where(a => a.Category == category);
        }

        if (!string.IsNullOrWhiteSpace(severity) && severity != "all")
        {
            query = query.Where(a => a.Severity == severity);
        }

        if (startDate.HasValue)
        {
            var start = startDate.Value.Date;
            query = query.Where(a => a.CreatedAt >= start);
        }

        if (endDate.HasValue)
        {
            var endExclusive = endDate.Value.Date.AddDays(1);
            query = query.Where(a => a.CreatedAt < endExclusive);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            query = query.Where(a =>
                a.Summary.Contains(q) ||
                a.ActorName.Contains(q) ||
                a.ActorEmail.Contains(q) ||
                (a.TargetCompanyName != null && a.TargetCompanyName.Contains(q)) ||
                (a.IpAddress != null && a.IpAddress.Contains(q)));
        }

        var orderedQuery = query.OrderByDescending(a => a.Id);
        var pagedLogs = await PagedResult<AdminAuditLog>.CreateAsync(orderedQuery, page, pageSize: 15);

        var vm = new AdminAuditLogsIndexViewModel
        {
            Search = search,
            ActorUserId = actorUserId,
            Category = category,
            Severity = severity,
            StartDate = startDate,
            EndDate = endDate,
            TotalLogCount = totalLogCount,
            Last24HoursCount = last24HoursCount,
            CriticalCount = criticalCount,
            ImpersonationCount = impersonationCount,
            PartnerLast7DaysCount = partnerLast7DaysCount,
            ChainStatus = chainStatus,
            Actors = actors,
            PagedLogs = pagedLogs
        };

        return View(vm);
    }
}
