using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Areas.Admin.Models;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Models.Enums;
using SepetMarket.Models.ViewModels;
using SepetMarket.Services;

namespace SepetMarket.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = AppRoles.PlatformAdmins)]
public class SupportController : Controller
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;
    private readonly ITenantService _tenantService;
    private readonly IAdminAuditService _auditService;

    public SupportController(
        AppDbContext context,
        UserManager<AppUser> userManager,
        ITenantService tenantService,
        IAdminAuditService auditService)
    {
        _context = context;
        _userManager = userManager;
        _tenantService = tenantService;
        _auditService = auditService;
    }

    public async Task<IActionResult> Index(
        string? search = null,
        int? companyId = null,
        string status = "all",
        string priority = "all",
        string category = "all",
        int page = 1)
    {
        if (_tenantService.IsImpersonating)
        {
            _tenantService.ClearImpersonatedCompany();
        }

        var companies = await _context.Companies
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new AdminCompanyDropdownItem
            {
                Id = c.Id,
                Name = c.Name,
                Code = c.Code,
                IsActive = c.IsActive
            })
            .ToListAsync();

        var allTickets = _context.SupportTickets.IgnoreQueryFilters().AsNoTracking();

        var totalCount = await allTickets.CountAsync();
        var waitingReplyCount = await allTickets.CountAsync(t =>
            t.Status == SupportTicketStatus.Open || t.Status == SupportTicketStatus.InProgress);
        var urgentOrHighOpenCount = await allTickets.CountAsync(t =>
            t.Status != SupportTicketStatus.Closed
            && (t.Priority == SupportTicketPriority.Urgent || t.Priority == SupportTicketPriority.High));
        var closedCount = await allTickets.CountAsync(t => t.Status == SupportTicketStatus.Closed);

        var query = allTickets.Include(t => t.Company).AsQueryable();

        if (companyId.HasValue && companyId.Value > 0)
        {
            query = query.Where(t => t.CompanyId == companyId.Value);
        }

        if (Enum.TryParse<SupportTicketStatus>(status, true, out var statusEnum))
        {
            query = query.Where(t => t.Status == statusEnum);
        }

        if (Enum.TryParse<SupportTicketPriority>(priority, true, out var prioEnum))
        {
            query = query.Where(t => t.Priority == prioEnum);
        }

        if (Enum.TryParse<SupportTicketCategory>(category, true, out var catEnum))
        {
            query = query.Where(t => t.Category == catEnum);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            query = query.Where(t =>
                t.TicketNo.Contains(q) ||
                t.Subject.Contains(q) ||
                t.CreatedByName.Contains(q) ||
                (t.Company != null && (t.Company.Name.Contains(q) || t.Company.Code.Contains(q))));
        }

        var ordered = query
            .OrderByDescending(t => t.Status == SupportTicketStatus.Open || t.Status == SupportTicketStatus.InProgress)
            .ThenByDescending(t => t.Status != SupportTicketStatus.Closed)
            .ThenByDescending(t => t.Priority)
            .ThenByDescending(t => t.LastMessageAt);

        var paged = await PagedResult<AdminSupportTicketListItem>.CreateAsync(
            ordered.Select(t => new AdminSupportTicketListItem
            {
                Id = t.Id,
                TicketNo = t.TicketNo,
                CompanyId = t.CompanyId,
                CompanyName = t.Company != null ? t.Company.Name : "-",
                CompanyCode = t.Company != null ? t.Company.Code : "-",
                Subject = t.Subject,
                Category = t.Category,
                Priority = t.Priority,
                Status = t.Status,
                CreatedByName = t.CreatedByName,
                CreatedAt = t.CreatedAt,
                LastMessageAt = t.LastMessageAt,
                LastMessageByAdmin = t.LastMessageByAdmin,
                MessageCount = t.Messages.Count
            }),
            page,
            pageSize: 10);

        var vm = new AdminSupportIndexViewModel
        {
            Search = search,
            CompanyIdFilter = companyId,
            StatusFilter = status,
            PriorityFilter = priority,
            CategoryFilter = category,
            TotalCount = totalCount,
            WaitingReplyCount = waitingReplyCount,
            UrgentOrHighOpenCount = urgentOrHighOpenCount,
            ClosedCount = closedCount,
            Companies = companies,
            PagedTickets = paged
        };

        return View(vm);
    }

    public async Task<IActionResult> Details(int id)
    {
        if (_tenantService.IsImpersonating)
        {
            _tenantService.ClearImpersonatedCompany();
        }

        var ticket = await _context.SupportTickets
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(t => t.Messages.OrderBy(m => m.CreatedAt))
            .FirstOrDefaultAsync(t => t.Id == id);

        if (ticket == null)
        {
            TempData["Error"] = "Destek talebi bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        var company = await _context.Companies
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == ticket.CompanyId);

        if (company == null)
        {
            TempData["Error"] = "Talebe bağlı mağaza kaydı bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        var vm = new AdminSupportDetailsViewModel
        {
            Ticket = ticket,
            Company = company
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reply(AdminReplyTicketViewModel model)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage
                ?? "Yanıt mesajı geçersiz.";
            return RedirectToAction(nameof(Details), new { id = model.TicketId });
        }

        var ticket = await _context.SupportTickets
            .IgnoreQueryFilters()
            .Include(t => t.Company)
            .FirstOrDefaultAsync(t => t.Id == model.TicketId);

        if (ticket == null)
        {
            TempData["Error"] = "Destek talebi bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        var isOwner = User.IsInRole(AppRoles.SystemOwner);
        var senderRole = isOwner ? AppRoles.SystemOwner : AppRoles.SuperAdmin;
        var now = DateTime.Now;
        var prevStatus = ticket.Status;

        _context.SupportTicketMessages.Add(new SupportTicketMessage
        {
            CompanyId = ticket.CompanyId,
            TicketId = ticket.Id,
            SenderUserId = user.Id,
            SenderName = user.FullName,
            SenderRole = senderRole,
            IsFromAdmin = true,
            Message = model.Message.Trim(),
            CreatedAt = now
        });

        ticket.LastMessageAt = now;
        ticket.LastMessageByAdmin = true;
        ticket.Status = model.CloseAfterReply ? SupportTicketStatus.Closed : SupportTicketStatus.Answered;
        ticket.UpdatedAt = now;

        if (model.CloseAfterReply)
        {
            ticket.ClosedAt = now;
            ticket.ClosedByName = user.FullName;
        }
        else
        {
            ticket.ClosedAt = null;
            ticket.ClosedByName = null;
        }

        await _context.SaveChangesAsync();

        var companyName = ticket.Company?.Name ?? $"Mağaza #{ticket.CompanyId}";
        var snippet = model.Message.Trim();
        if (snippet.Length > 180) snippet = snippet[..180] + "…";

        await _auditService.LogAsync(new AdminAuditEntry
        {
            Category = AuditCategories.Support,
            Action = model.CloseAfterReply ? "TicketRepliedAndClosed" : "TicketReplied",
            Severity = AuditSeverities.Info,
            TargetCompanyId = ticket.CompanyId,
            TargetCompanyName = companyName,
            TargetEntityId = ticket.TicketNo,
            Summary = model.CloseAfterReply
                ? $"'{ticket.TicketNo}' ({companyName}) destek talebine yanıt verildi ve talep KAPATILDI."
                : $"'{ticket.TicketNo}' ({companyName}) destek talebine yanıt verildi.",
            OldValues = new { Durum = SupportTicketDisplayHelper.StatusLabel(prevStatus) },
            NewValues = new
            {
                Durum = SupportTicketDisplayHelper.StatusLabel(ticket.Status),
                YanitOzeti = snippet
            }
        });

        TempData["Success"] = model.CloseAfterReply
            ? "Yanıt gönderildi ve destek talebi kapatıldı."
            : "Yanıt mağazaya başarıyla iletildi.";

        return RedirectToAction(nameof(Details), new { id = ticket.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(int id, SupportTicketStatus status)
    {
        var ticket = await _context.SupportTickets
            .IgnoreQueryFilters()
            .Include(t => t.Company)
            .FirstOrDefaultAsync(t => t.Id == id);

        if (ticket == null)
        {
            TempData["Error"] = "Destek talebi bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.GetUserAsync(User);
        var prevStatus = ticket.Status;
        if (prevStatus == status)
        {
            return RedirectToAction(nameof(Details), new { id = ticket.Id });
        }

        ticket.Status = status;
        ticket.UpdatedAt = DateTime.Now;
        if (status == SupportTicketStatus.Closed)
        {
            ticket.ClosedAt = DateTime.Now;
            ticket.ClosedByName = user?.FullName ?? User.Identity?.Name ?? "Destek Ekibi";
        }
        else
        {
            ticket.ClosedAt = null;
            ticket.ClosedByName = null;
        }

        await _context.SaveChangesAsync();

        var companyName = ticket.Company?.Name ?? $"Mağaza #{ticket.CompanyId}";
        await _auditService.LogAsync(new AdminAuditEntry
        {
            Category = AuditCategories.Support,
            Action = "TicketStatusChanged",
            Severity = status == SupportTicketStatus.Closed ? AuditSeverities.Warning : AuditSeverities.Info,
            TargetCompanyId = ticket.CompanyId,
            TargetCompanyName = companyName,
            TargetEntityId = ticket.TicketNo,
            Summary = $"'{ticket.TicketNo}' ({companyName}) destek talebinin durumu değiştirildi: {SupportTicketDisplayHelper.StatusLabel(prevStatus)} → {SupportTicketDisplayHelper.StatusLabel(status)}",
            OldValues = new { Durum = SupportTicketDisplayHelper.StatusLabel(prevStatus) },
            NewValues = new { Durum = SupportTicketDisplayHelper.StatusLabel(status) }
        });

        TempData["Success"] = $"Talep durumu '{SupportTicketDisplayHelper.StatusLabel(status)}' olarak güncellendi.";
        return RedirectToAction(nameof(Details), new { id = ticket.Id });
    }
}
