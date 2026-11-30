using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Areas.Admin.Models;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Models.ViewModels;
using SepetMarket.Services;

namespace SepetMarket.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = AppRoles.PlatformAdmins)]
public class UsersController : Controller
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;
    private readonly ITenantService _tenantService;
    private readonly IAdminAuditService _auditService;

    public UsersController(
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

    public async Task<IActionResult> Index(string? search = null, int? companyId = null, string role = "all", int page = 1)
    {
        if (_tenantService.IsImpersonating)
        {
            _tenantService.ClearImpersonatedCompany();
        }

        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var isSystemOwner = _tenantService.IsSystemOwner;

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

        var companyLookup = companies.ToDictionary(c => c.Id, c => c.Name);

        // Seçenek A: SuperAdmin oturumunda SystemOwner hesapları tamamen gizlenir
        var ownerUserIds = isSystemOwner
            ? new List<string>()
            : await (
                from ur in _context.UserRoles.AsNoTracking()
                join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where r.Name == AppRoles.SystemOwner
                select ur.UserId
            ).ToListAsync();

        // Üst 4 KPI kartı için genel sayımlar
        var visibleUsersQuery = _context.Users.AsNoTracking().AsQueryable();
        if (ownerUserIds.Count > 0)
        {
            visibleUsersQuery = visibleUsersQuery.Where(u => !ownerUserIds.Contains(u.Id));
        }

        var totalUsers = await visibleUsersQuery.CountAsync();
        var activeUsers = await visibleUsersQuery.CountAsync(u => u.IsActive);

        var roleCounts = await (
            from ur in _context.UserRoles.AsNoTracking()
            join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where isSystemOwner || r.Name != AppRoles.SystemOwner
            group ur by r.Name into g
            select new { RoleName = g.Key ?? "", Count = g.Count() }
        ).ToDictionaryAsync(x => x.RoleName, x => x.Count);

        roleCounts.TryGetValue(AppRoles.CompanyAdmin, out var companyAdminCount);
        roleCounts.TryGetValue(AppRoles.Cashier, out var cashierCount);

        // SQL seviyesinde filtrelenmiş kullanıcı + rol sorgusu (LIMIT/OFFSET sayfalama)
        var baseQuery =
            from u in _context.Users.AsNoTracking()
            join ur in _context.UserRoles.AsNoTracking() on u.Id equals ur.UserId into urJoin
            from ur in urJoin.DefaultIfEmpty()
            join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id into rJoin
            from r in rJoin.DefaultIfEmpty()
            select new
            {
                User = u,
                RoleName = r != null && r.Name != null ? r.Name : AppRoles.Cashier
            };

        if (!isSystemOwner)
        {
            baseQuery = baseQuery.Where(x => x.RoleName != AppRoles.SystemOwner);
            if (string.Equals(role, AppRoles.SystemOwner, StringComparison.Ordinal))
            {
                role = "all";
            }
        }

        if (companyId.HasValue && companyId.Value > 0)
        {
            baseQuery = baseQuery.Where(x => x.User.CompanyId == companyId.Value);
        }

        if (!string.IsNullOrWhiteSpace(role) && role != "all")
        {
            baseQuery = baseQuery.Where(x => x.RoleName == role);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            var matchedCompanyIds = companies
                .Where(c => c.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || c.Code.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Select(c => c.Id)
                .ToList();

            baseQuery = baseQuery.Where(x =>
                x.User.FullName.Contains(q) ||
                (x.User.Email != null && x.User.Email.Contains(q)) ||
                (x.User.PhoneNumber != null && x.User.PhoneNumber.Contains(q)) ||
                (x.User.CompanyId != null && matchedCompanyIds.Contains(x.User.CompanyId.Value)));
        }

        var orderedQuery = baseQuery
            .OrderByDescending(x => x.RoleName == AppRoles.SystemOwner)
            .ThenByDescending(x => x.RoleName == AppRoles.SuperAdmin)
            .ThenBy(x => x.User.CompanyId ?? 0)
            .ThenByDescending(x => x.RoleName == AppRoles.CompanyAdmin)
            .ThenBy(x => x.User.FullName);

        var pagedRaw = await PagedResult<AdminGlobalUserItem>.CreateAsync(
            orderedQuery.Select(x => new AdminGlobalUserItem
            {
                Id = x.User.Id,
                FullName = x.User.FullName,
                Email = x.User.Email ?? string.Empty,
                PhoneNumber = x.User.PhoneNumber,
                CompanyId = x.User.CompanyId,
                Role = x.RoleName,
                IsActive = x.User.IsActive,
                CreatedAt = x.User.CreatedAt,
                IsCurrentUser = x.User.Id == currentUserId
            }),
            page,
            pageSize: 10);

        foreach (var item in pagedRaw.Items)
        {
            item.CompanyName = item.CompanyId.HasValue && companyLookup.TryGetValue(item.CompanyId.Value, out var cName)
                ? cName
                : "Sistem Yönetimi";
        }

        var vm = new AdminUsersIndexViewModel
        {
            Search = search,
            CompanyIdFilter = companyId,
            RoleFilter = role,
            TotalUsers = totalUsers,
            ActiveUsers = activeUsers,
            CompanyAdminCount = companyAdminCount,
            CashierCount = cashierCount,
            IsSystemOwnerView = isSystemOwner,
            Companies = companies,
            PagedUsers = pagedRaw
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AdminCreateUserViewModel model)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage
                ?? "Lütfen form alanlarını kontrol ediniz.";
            return RedirectToAction(nameof(Index));
        }

        var isSystemOwner = _tenantService.IsSystemOwner;
        var isCreatingSuperAdmin = string.Equals(model.Role, AppRoles.SuperAdmin, StringComparison.Ordinal);

        if (isCreatingSuperAdmin)
        {
            if (!isSystemOwner)
            {
                TempData["Error"] = "Yeni SuperAdmin hesabı oluşturma yetkisi yalnızca Sistem Kurucusuna aittir.";
                return RedirectToAction(nameof(Index));
            }
        }
        else if (model.Role != AppRoles.CompanyAdmin && model.Role != AppRoles.Cashier)
        {
            TempData["Error"] = "Geçersiz rol seçimi.";
            return RedirectToAction(nameof(Index));
        }

        int? targetCompanyId = null;
        string targetCompanyName = "Sistem Yönetimi";

        if (!isCreatingSuperAdmin)
        {
            if (!model.CompanyId.HasValue || model.CompanyId.Value <= 0)
            {
                TempData["Error"] = "Mağaza seçimi zorunludur.";
                return RedirectToAction(nameof(Index));
            }

            var company = await _context.Companies
                .AsNoTracking()
                .Where(c => c.Id == model.CompanyId.Value)
                .Select(c => new { c.Id, c.Name })
                .FirstOrDefaultAsync();

            if (company == null)
            {
                TempData["Error"] = "Seçilen mağaza bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            targetCompanyId = company.Id;
            targetCompanyName = company.Name;
        }

        var email = model.Email.Trim();
        if (await _userManager.FindByEmailAsync(email) != null || await _userManager.FindByNameAsync(email) != null)
        {
            TempData["Error"] = $"'{email}' e-posta adresi sistemde zaten kayıtlı.";
            return RedirectToAction(nameof(Index));
        }

        var phoneDigits = new string((model.PhoneNumber ?? string.Empty).Where(char.IsDigit).ToArray());
        if (phoneDigits.Length != 11 || !phoneDigits.StartsWith('0'))
        {
            TempData["Error"] = "Telefon numarası 0 ile başlayan 11 rakamdan oluşmalıdır (Örn: 0532 123 45 67).";
            return RedirectToAction(nameof(Index));
        }
        var formattedPhone = $"{phoneDigits[..4]} {phoneDigits[4..7]} {phoneDigits[7..9]} {phoneDigits[9..11]}";

        var user = new AppUser
        {
            FullName = model.FullName.Trim(),
            UserName = email,
            Email = email,
            PhoneNumber = formattedPhone,
            EmailConfirmed = true,
            CompanyId = targetCompanyId,
            IsActive = true,
            CreatedAt = DateTime.Now
        };

        var createResult = await _userManager.CreateAsync(user, model.Password);
        if (!createResult.Succeeded)
        {
            TempData["Error"] = string.Join(" ", createResult.Errors.Select(e => e.Description));
            return RedirectToAction(nameof(Index));
        }

        await _userManager.AddToRoleAsync(user, model.Role);

        await _auditService.LogAsync(new AdminAuditEntry
        {
            Category = AuditCategories.User,
            Action = "UserCreated",
            Severity = isCreatingSuperAdmin ? AuditSeverities.Critical : AuditSeverities.Warning,
            TargetCompanyId = targetCompanyId,
            TargetCompanyName = targetCompanyName,
            TargetEntityId = user.Id,
            Summary = isCreatingSuperAdmin
                ? $"Yeni SuperAdmin hesabı oluşturuldu: {user.FullName} ({user.Email})"
                : $"'{targetCompanyName}' mağazasına yeni kullanıcı eklendi: {user.FullName} ({user.Email}) · {model.Role}",
            NewValues = new
            {
                AdSoyad = user.FullName,
                Eposta = user.Email,
                Telefon = user.PhoneNumber,
                Rol = model.Role,
                Magaza = targetCompanyName
            }
        });

        TempData["Success"] = $"'{user.FullName}' kullanıcısı ({model.Role}) başarıyla oluşturuldu.";
        return targetCompanyId.HasValue
            ? RedirectToAction(nameof(Index), new { companyId = targetCompanyId.Value })
            : RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(AdminEditUserViewModel model)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage
                ?? "Lütfen form alanlarını kontrol ediniz.";
            return RedirectToAction(nameof(Index));
        }

        var isSystemOwner = _tenantService.IsSystemOwner;
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var targetUser = await _userManager.FindByIdAsync(model.Id);
        if (targetUser == null)
        {
            TempData["Error"] = "Kullanıcı bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        var currentRoles = await _userManager.GetRolesAsync(targetUser);
        var targetIsOwner = currentRoles.Contains(AppRoles.SystemOwner);
        var targetIsSuper = currentRoles.Contains(AppRoles.SuperAdmin);

        if (targetIsOwner)
        {
            TempData["Error"] = "Sistem Kurucusu hesabı bu formdan düzenlenemez.";
            return RedirectToAction(nameof(Index));
        }

        if (targetIsSuper && !isSystemOwner)
        {
            TempData["Error"] = "SuperAdmin hesapları yalnızca Sistem Kurucusu tarafından düzenlenebilir.";
            return RedirectToAction(nameof(Index));
        }

        if (targetUser.Id == currentUserId)
        {
            TempData["Error"] = "Kendi hesabınızı 'Şifre Ayarlarım' sayfasından güncelleyebilirsiniz.";
            return RedirectToAction(nameof(Index));
        }

        var desiredIsSuper = string.Equals(model.Role, AppRoles.SuperAdmin, StringComparison.Ordinal);
        if (desiredIsSuper)
        {
            if (!isSystemOwner)
            {
                TempData["Error"] = "SuperAdmin rolü atama yetkisi yalnızca Sistem Kurucusuna aittir.";
                return RedirectToAction(nameof(Index));
            }
        }
        else if (model.Role != AppRoles.CompanyAdmin && model.Role != AppRoles.Cashier)
        {
            TempData["Error"] = "Geçersiz rol seçimi.";
            return RedirectToAction(nameof(Index));
        }

        int? newCompanyId = null;
        string newCompanyName = "Sistem Yönetimi";

        if (!desiredIsSuper)
        {
            if (!model.CompanyId.HasValue || model.CompanyId.Value <= 0)
            {
                TempData["Error"] = "Mağaza seçimi zorunludur.";
                return RedirectToAction(nameof(Index));
            }

            var company = await _context.Companies
                .AsNoTracking()
                .Where(c => c.Id == model.CompanyId.Value)
                .Select(c => new { c.Id, c.Name })
                .FirstOrDefaultAsync();

            if (company == null)
            {
                TempData["Error"] = "Seçilen mağaza bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            newCompanyId = company.Id;
            newCompanyName = company.Name;
        }

        var oldCompanyName = targetUser.CompanyId.HasValue
            ? (await _context.Companies.AsNoTracking().Where(c => c.Id == targetUser.CompanyId.Value).Select(c => c.Name).FirstOrDefaultAsync() ?? "-")
            : "Sistem Yönetimi";
        var oldRole = currentRoles.FirstOrDefault() ?? AppRoles.Cashier;

        var oldSnapshot = new
        {
            AdSoyad = targetUser.FullName,
            Eposta = targetUser.Email,
            Telefon = targetUser.PhoneNumber,
            Rol = oldRole,
            Magaza = oldCompanyName,
            Durum = targetUser.IsActive ? "Aktif" : "Pasif"
        };

        var newEmail = model.Email.Trim();
        if (!string.Equals(targetUser.Email, newEmail, StringComparison.OrdinalIgnoreCase))
        {
            var existing = await _userManager.FindByEmailAsync(newEmail);
            if (existing != null && existing.Id != targetUser.Id)
            {
                TempData["Error"] = $"'{newEmail}' e-posta adresi başka bir hesap tarafından kullanılıyor.";
                return RedirectToAction(nameof(Index));
            }

            await _userManager.SetEmailAsync(targetUser, newEmail);
            await _userManager.SetUserNameAsync(targetUser, newEmail);
        }

        var phoneDigits = new string((model.PhoneNumber ?? string.Empty).Where(char.IsDigit).ToArray());
        if (phoneDigits.Length != 11 || !phoneDigits.StartsWith('0'))
        {
            TempData["Error"] = "Telefon numarası 0 ile başlayan 11 rakamdan oluşmalıdır (Örn: 0532 123 45 67).";
            return RedirectToAction(nameof(Index));
        }
        var formattedPhone = $"{phoneDigits[..4]} {phoneDigits[4..7]} {phoneDigits[7..9]} {phoneDigits[9..11]}";

        targetUser.FullName = model.FullName.Trim();
        targetUser.PhoneNumber = formattedPhone;
        targetUser.CompanyId = newCompanyId;
        targetUser.IsActive = model.IsActive;

        var updateResult = await _userManager.UpdateAsync(targetUser);
        if (!updateResult.Succeeded)
        {
            TempData["Error"] = string.Join(" ", updateResult.Errors.Select(e => e.Description));
            return RedirectToAction(nameof(Index));
        }

        // Rol değişikliği varsa uygula
        if (!currentRoles.Contains(model.Role))
        {
            await _userManager.RemoveFromRolesAsync(targetUser, currentRoles);
            await _userManager.AddToRoleAsync(targetUser, model.Role);
        }

        // İsteğe bağlı şifre sıfırlama
        var passwordUpdated = false;
        if (!string.IsNullOrWhiteSpace(model.NewPassword))
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(targetUser);
            var resetResult = await _userManager.ResetPasswordAsync(targetUser, token, model.NewPassword);
            if (!resetResult.Succeeded)
            {
                TempData["Error"] = "Bilgiler güncellendi ancak şifre sıfırlanamadı: " + string.Join(" ", resetResult.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(Index));
            }
            passwordUpdated = true;
        }

        await _userManager.UpdateSecurityStampAsync(targetUser);

        var newSnapshot = new
        {
            AdSoyad = targetUser.FullName,
            Eposta = targetUser.Email,
            Telefon = targetUser.PhoneNumber,
            Rol = model.Role,
            Magaza = newCompanyName,
            Durum = targetUser.IsActive ? "Aktif" : "Pasif",
            SifreSifirlandi = passwordUpdated ? "Evet" : "Hayır"
        };

        await _auditService.LogAsync(new AdminAuditEntry
        {
            Category = AuditCategories.User,
            Action = passwordUpdated ? "PasswordReset" : "UserUpdated",
            Severity = passwordUpdated || desiredIsSuper || targetIsSuper ? AuditSeverities.Critical : AuditSeverities.Warning,
            TargetCompanyId = newCompanyId,
            TargetCompanyName = newCompanyName,
            TargetEntityId = targetUser.Id,
            Summary = passwordUpdated
                ? $"'{targetUser.FullName}' ({targetUser.Email}) kullanıcısının bilgileri güncellendi ve ŞİFRESİ SIFIRLANDI."
                : $"'{targetUser.FullName}' ({targetUser.Email}) kullanıcı bilgileri güncellendi.",
            OldValues = oldSnapshot,
            NewValues = newSnapshot
        });

        TempData["Success"] = passwordUpdated
            ? $"'{targetUser.FullName}' kullanıcısının bilgileri ve şifresi güncellendi."
            : $"'{targetUser.FullName}' kullanıcısının bilgileri güncellendi.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(string id)
    {
        var isSystemOwner = _tenantService.IsSystemOwner;
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var targetUser = await _userManager.FindByIdAsync(id);
        if (targetUser == null)
        {
            TempData["Error"] = "Kullanıcı bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        var targetRoles = await _userManager.GetRolesAsync(targetUser);
        var targetIsOwner = targetRoles.Contains(AppRoles.SystemOwner);
        var targetIsSuper = targetRoles.Contains(AppRoles.SuperAdmin);

        if (targetUser.Id == currentUserId || targetIsOwner)
        {
            TempData["Error"] = "Bu hesap pasife alınamaz.";
            return RedirectToAction(nameof(Index));
        }

        if (targetIsSuper && !isSystemOwner)
        {
            TempData["Error"] = "SuperAdmin hesaplarının durumu yalnızca Sistem Kurucusu tarafından değiştirilebilir.";
            return RedirectToAction(nameof(Index));
        }

        var prevActive = targetUser.IsActive;
        targetUser.IsActive = !targetUser.IsActive;
        await _userManager.UpdateAsync(targetUser);
        await _userManager.UpdateSecurityStampAsync(targetUser);

        var compName = targetUser.CompanyId.HasValue
            ? (await _context.Companies.AsNoTracking().Where(c => c.Id == targetUser.CompanyId.Value).Select(c => c.Name).FirstOrDefaultAsync() ?? "-")
            : "Sistem Yönetimi";

        await _auditService.LogAsync(new AdminAuditEntry
        {
            Category = AuditCategories.User,
            Action = "UserStatusChanged",
            Severity = targetIsSuper ? AuditSeverities.Critical : AuditSeverities.Warning,
            TargetCompanyId = targetUser.CompanyId,
            TargetCompanyName = compName,
            TargetEntityId = targetUser.Id,
            Summary = targetUser.IsActive
                ? $"'{targetUser.FullName}' ({targetUser.Email}) hesabı tekrar AKTİF edildi."
                : $"'{targetUser.FullName}' ({targetUser.Email}) hesabı PASİFE alındı.",
            OldValues = new { Durum = prevActive ? "Aktif" : "Pasif" },
            NewValues = new { Durum = targetUser.IsActive ? "Aktif" : "Pasif" }
        });

        TempData["Success"] = targetUser.IsActive
            ? $"'{targetUser.FullName}' hesabı aktif edildi."
            : $"'{targetUser.FullName}' hesabı pasife alındı ve açık oturumu sonlandırıldı.";

        return RedirectToAction(nameof(Index));
    }
}
