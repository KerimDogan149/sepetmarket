using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Models.Enums;
using SepetMarket.Models.ViewModels;
using SepetMarket.Services;

namespace SepetMarket.Controllers;

/// <summary>
/// Mağaza tarafı Destek Talepleri (Hem Mağaza Yöneticisi hem Kasiyer erişebilir).
/// Multi-tenant Global Query Filter sayesinde her mağaza yalnızca kendi taleplerini görür.
/// </summary>
[Authorize]
public class SupportController : Controller
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;
    private readonly ITenantService _tenantService;

    public SupportController(
        AppDbContext context,
        UserManager<AppUser> userManager,
        ITenantService tenantService)
    {
        _context = context;
        _userManager = userManager;
        _tenantService = tenantService;
    }

    public async Task<IActionResult> Index(string? search = null, string status = "all", string category = "all", int page = 1)
    {
        if (!_tenantService.HasTenant)
        {
            if (_tenantService.IsSuperAdmin)
                return RedirectToAction("Index", "Support", new { area = "Admin" });

            return RedirectToAction("Index", "Home");
        }

        var companyName = await _context.Companies
            .AsNoTracking()
            .Where(c => c.Id == _tenantService.RequiredCompanyId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync() ?? _tenantService.CompanyName;

        // KPI sayımları (mevcut mağaza — Global Query Filter aktif)
        var totalCount = await _context.SupportTickets.AsNoTracking().CountAsync();
        var openOrInProgress = await _context.SupportTickets.AsNoTracking()
            .CountAsync(t => t.Status == SupportTicketStatus.Open || t.Status == SupportTicketStatus.InProgress);
        var answeredCount = await _context.SupportTickets.AsNoTracking()
            .CountAsync(t => t.Status == SupportTicketStatus.Answered);
        var closedCount = await _context.SupportTickets.AsNoTracking()
            .CountAsync(t => t.Status == SupportTicketStatus.Closed);

        var query = _context.SupportTickets.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            query = query.Where(t =>
                t.TicketNo.Contains(q) ||
                t.Subject.Contains(q) ||
                t.CreatedByName.Contains(q));
        }

        if (Enum.TryParse<SupportTicketStatus>(status, true, out var statusEnum))
        {
            query = query.Where(t => t.Status == statusEnum);
        }

        if (Enum.TryParse<SupportTicketCategory>(category, true, out var catEnum))
        {
            query = query.Where(t => t.Category == catEnum);
        }

        var ordered = query
            .OrderByDescending(t => t.Status == SupportTicketStatus.Answered)
            .ThenByDescending(t => t.Status != SupportTicketStatus.Closed)
            .ThenByDescending(t => t.LastMessageAt);

        var pagedTickets = await PagedResult<SupportTicket>.CreateAsync(ordered, page, pageSize: 10);

        var vm = new StoreSupportIndexViewModel
        {
            CompanyName = companyName,
            Search = search,
            StatusFilter = status,
            CategoryFilter = category,
            TotalCount = totalCount,
            OpenOrInProgressCount = openOrInProgress,
            AnsweredCount = answeredCount,
            ClosedCount = closedCount,
            PagedTickets = pagedTickets
        };

        return View(vm);
    }

    public async Task<IActionResult> Details(int id)
    {
        if (!_tenantService.HasTenant)
        {
            if (_tenantService.IsSuperAdmin)
                return RedirectToAction("Details", "Support", new { area = "Admin", id });

            return RedirectToAction("Index", "Home");
        }

        var ticket = await _context.SupportTickets
            .AsNoTracking()
            .Include(t => t.Messages.OrderBy(m => m.CreatedAt))
            .FirstOrDefaultAsync(t => t.Id == id);

        if (ticket == null)
        {
            TempData["Error"] = "Destek talebi bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        return View(ticket);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateSupportTicketViewModel model)
    {
        if (!_tenantService.HasTenant)
        {
            TempData["Error"] = "Aktif mağaza bağlamı bulunamadı.";
            return RedirectToAction("Index", "Home");
        }

        if (!ModelState.IsValid)
        {
            TempData["Error"] = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage
                ?? "Lütfen talep bilgilerini eksiksiz doldurunuz.";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account");
        }

        var roles = await _userManager.GetRolesAsync(user);
        var senderRole = roles.FirstOrDefault() ?? AppRoles.Cashier;
        var now = DateTime.Now;
        var ticketNo = await GenerateTicketNoAsync();

        var ticket = new SupportTicket
        {
            CompanyId = _tenantService.RequiredCompanyId,
            TicketNo = ticketNo,
            Subject = model.Subject.Trim(),
            Category = model.Category,
            Priority = model.Priority,
            Status = SupportTicketStatus.Open,
            CreatedByUserId = user.Id,
            CreatedByName = user.FullName,
            CreatedByEmail = user.Email ?? string.Empty,
            LastMessageAt = now,
            LastMessageByAdmin = false,
            CreatedAt = now
        };

        ticket.Messages.Add(new SupportTicketMessage
        {
            CompanyId = _tenantService.RequiredCompanyId,
            SenderUserId = user.Id,
            SenderName = user.FullName,
            SenderRole = senderRole,
            IsFromAdmin = false,
            Message = model.Message.Trim(),
            CreatedAt = now
        });

        _context.SupportTickets.Add(ticket);
        await _context.SaveChangesAsync();

        TempData["Success"] = $"'{ticket.TicketNo}' numaralı destek talebiniz başarıyla oluşturuldu.";
        return RedirectToAction(nameof(Details), new { id = ticket.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reply(ReplySupportTicketViewModel model)
    {
        if (!_tenantService.HasTenant)
        {
            TempData["Error"] = "Aktif mağaza bağlamı bulunamadı.";
            return RedirectToAction("Index", "Home");
        }

        if (!ModelState.IsValid)
        {
            TempData["Error"] = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage
                ?? "Yanıt mesajı geçersiz.";
            return RedirectToAction(nameof(Details), new { id = model.TicketId });
        }

        var ticket = await _context.SupportTickets.FirstOrDefaultAsync(t => t.Id == model.TicketId);
        if (ticket == null)
        {
            TempData["Error"] = "Destek talebi bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        if (ticket.Status == SupportTicketStatus.Closed)
        {
            TempData["Error"] = "Kapatılmış bir destek talebine yeni mesaj eklenemez. Gerekirse yeni bir talep açabilirsiniz.";
            return RedirectToAction(nameof(Details), new { id = ticket.Id });
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account");
        }

        var roles = await _userManager.GetRolesAsync(user);
        var senderRole = roles.FirstOrDefault() ?? AppRoles.Cashier;
        var now = DateTime.Now;

        _context.SupportTicketMessages.Add(new SupportTicketMessage
        {
            CompanyId = ticket.CompanyId,
            TicketId = ticket.Id,
            SenderUserId = user.Id,
            SenderName = user.FullName,
            SenderRole = senderRole,
            IsFromAdmin = false,
            Message = model.Message.Trim(),
            CreatedAt = now
        });

        ticket.LastMessageAt = now;
        ticket.LastMessageByAdmin = false;
        ticket.Status = SupportTicketStatus.Open;
        ticket.UpdatedAt = now;

        await _context.SaveChangesAsync();

        TempData["Success"] = "Yanıtınız destek ekibine iletildi.";
        return RedirectToAction(nameof(Details), new { id = ticket.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Close(int id)
    {
        if (!_tenantService.HasTenant)
        {
            return RedirectToAction("Index", "Home");
        }

        var ticket = await _context.SupportTickets.FirstOrDefaultAsync(t => t.Id == id);
        if (ticket == null)
        {
            TempData["Error"] = "Destek talebi bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        if (ticket.Status != SupportTicketStatus.Closed)
        {
            var userName = User.FindFirstValue(TenantClaimTypes.FullName) ?? User.Identity?.Name ?? "Mağaza Kullanıcısı";
            ticket.Status = SupportTicketStatus.Closed;
            ticket.ClosedAt = DateTime.Now;
            ticket.ClosedByName = userName;
            ticket.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();
        }

        TempData["Success"] = $"'{ticket.TicketNo}' numaralı destek talebi çözüldü olarak kapatıldı.";
        return RedirectToAction(nameof(Details), new { id = ticket.Id });
    }

    private async Task<string> GenerateTicketNoAsync()
    {
        var prefix = $"DST-{DateTime.Today:yyyyMMdd}-";
        var existingCount = await _context.SupportTickets
            .AsNoTracking()
            .CountAsync(t => t.TicketNo.StartsWith(prefix));

        var seq = existingCount + 1;
        var candidate = $"{prefix}{seq:D3}";
        while (await _context.SupportTickets.AsNoTracking().AnyAsync(t => t.TicketNo == candidate))
        {
            seq++;
            candidate = $"{prefix}{seq:D3}";
        }

        return candidate;
    }
}
