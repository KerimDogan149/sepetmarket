using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Models.ViewModels;
using SepetMarket.Services;

namespace SepetMarket.Controllers;

[Authorize(Roles = AppRoles.CompanyManagers)]
public class UsersController : Controller
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;
    private readonly ITenantService _tenantService;

    public UsersController(
        AppDbContext context,
        UserManager<AppUser> userManager,
        ITenantService tenantService)
    {
        _context = context;
        _userManager = userManager;
        _tenantService = tenantService;
    }

    public async Task<IActionResult> Index(string? search = null)
    {
        if (!_tenantService.HasTenant)
        {
            TempData["Error"] = "Personel yönetimi için önce bir mağaza bağlamı seçilmelidir.";
            return RedirectToAction("Index", "Home");
        }

        var companyId = _tenantService.RequiredCompanyId;
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

        var companyName = await _context.Companies
            .AsNoTracking()
            .Where(c => c.Id == companyId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync() ?? _tenantService.CompanyName;

        // Sadece aktif mağazaya bağlı kullanıcılar (CompanyId izolasyonu)
        var allCompanyUsers = await _context.Users
            .AsNoTracking()
            .Where(u => u.CompanyId == companyId)
            .OrderByDescending(u => u.IsActive)
            .ThenBy(u => u.FullName)
            .ToListAsync();

        var userIds = allCompanyUsers.Select(u => u.Id).ToList();

        // N+1 önlemek için rolleri tek sorguda çek
        var userRolesList = await (
            from ur in _context.UserRoles.AsNoTracking()
            join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where userIds.Contains(ur.UserId)
            select new { ur.UserId, RoleName = r.Name ?? "" }
        ).ToListAsync();

        var roleLookup = userRolesList
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => g.First().RoleName);

        // Her personelin bu mağazadaki geçerli satış adedini tek sorguda çek (Global Query Filter aktif)
        var salesCounts = await _context.Sales
            .AsNoTracking()
            .Where(s => !s.IsCancelled && s.AppUserId != null)
            .GroupBy(s => s.AppUserId!)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count);

        var items = allCompanyUsers.Select(u => new CompanyUserItemViewModel
        {
            Id = u.Id,
            FullName = u.FullName,
            UserName = u.UserName ?? string.Empty,
            Email = u.Email ?? string.Empty,
            PhoneNumber = u.PhoneNumber,
            Role = roleLookup.TryGetValue(u.Id, out var rName) ? rName : AppRoles.Cashier,
            IsActive = u.IsActive,
            CreatedAt = u.CreatedAt,
            SalesCount = salesCounts.TryGetValue(u.Id, out var cnt) ? cnt : 0,
            IsCurrentUser = u.Id == currentUserId
        }).ToList();

        var totalCount = items.Count;
        var activeCount = items.Count(x => x.IsActive);
        var cashierCount = items.Count(x => x.Role == AppRoles.Cashier);
        var adminCount = items.Count(x => x.Role == AppRoles.CompanyAdmin);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim().ToLower(new System.Globalization.CultureInfo("tr-TR"));
            items = items.Where(u =>
                u.FullName.ToLower(new System.Globalization.CultureInfo("tr-TR")).Contains(q) ||
                u.UserName.ToLowerInvariant().Contains(q) ||
                u.Email.ToLowerInvariant().Contains(q) ||
                (!string.IsNullOrEmpty(u.PhoneNumber) && u.PhoneNumber.Contains(q))
            ).ToList();
        }

        // Yöneticiler üstte, ardından aktif kasiyerler
        items = items
            .OrderByDescending(u => u.Role == AppRoles.CompanyAdmin)
            .ThenByDescending(u => u.IsActive)
            .ThenBy(u => u.FullName)
            .ToList();

        var vm = new CompanyUsersIndexViewModel
        {
            CompanyId = companyId,
            CompanyName = companyName,
            CurrentUserId = currentUserId,
            Search = search,
            TotalCount = totalCount,
            ActiveCount = activeCount,
            CashierCount = cashierCount,
            AdminCount = adminCount,
            Users = items
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCashier(CreateCashierViewModel model)
    {
        if (!_tenantService.HasTenant)
        {
            TempData["Error"] = "Aktif mağaza bağlamı bulunamadı.";
            return RedirectToAction("Index", "Home");
        }

        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage
                ?? "Lütfen tüm zorunlu alanları doğru şekilde doldurunuz.";
            TempData["Error"] = firstError;
            return RedirectToAction(nameof(Index));
        }

        var companyId = _tenantService.RequiredCompanyId;
        var email = model.Email.Trim();

        if (await _userManager.FindByEmailAsync(email) != null || await _userManager.FindByNameAsync(email) != null)
        {
            TempData["Error"] = $"'{email}' e-posta adresi sistemde zaten kayıtlı.";
            return RedirectToAction(nameof(Index));
        }

        var rawPhoneDigits = new string((model.PhoneNumber ?? string.Empty).Where(char.IsDigit).ToArray());
        if (rawPhoneDigits.Length != 11 || !rawPhoneDigits.StartsWith('0'))
        {
            TempData["Error"] = "Telefon numarası 0 ile başlayan 11 rakamdan oluşmalıdır (Örn: 0532 123 45 67).";
            return RedirectToAction(nameof(Index));
        }
        var formattedPhone = $"{rawPhoneDigits[..4]} {rawPhoneDigits[4..7]} {rawPhoneDigits[7..9]} {rawPhoneDigits[9..11]}";

        var cashier = new AppUser
        {
            FullName = model.FullName.Trim(),
            UserName = email,
            Email = email,
            PhoneNumber = formattedPhone,
            EmailConfirmed = true,
            CompanyId = companyId,
            IsActive = true,
            CreatedAt = DateTime.Now
        };

        var createResult = await _userManager.CreateAsync(cashier, model.Password);
        if (!createResult.Succeeded)
        {
            TempData["Error"] = TranslateIdentityErrors(createResult);
            return RedirectToAction(nameof(Index));
        }

        // Mağaza yöneticisi bu ekrandan her zaman yalnızca Kasiyer (Cashier) rolü oluşturabilir
        var roleResult = await _userManager.AddToRoleAsync(cashier, AppRoles.Cashier);
        if (!roleResult.Succeeded)
        {
            await _userManager.DeleteAsync(cashier);
            TempData["Error"] = "Kasiyer rolü atanırken hata oluştu.";
            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = $"'{cashier.FullName}' kasiyer hesabı başarıyla oluşturuldu.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditCashier(EditCashierViewModel model)
    {
        if (!_tenantService.HasTenant)
        {
            TempData["Error"] = "Aktif mağaza bağlamı bulunamadı.";
            return RedirectToAction("Index", "Home");
        }

        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage
                ?? "Lütfen form alanlarını kontrol ediniz.";
            TempData["Error"] = firstError;
            return RedirectToAction(nameof(Index));
        }

        var companyId = _tenantService.RequiredCompanyId;
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var isSuperAdmin = _tenantService.IsSuperAdmin;

        var targetUser = await _userManager.FindByIdAsync(model.Id);
        if (targetUser == null || targetUser.CompanyId != companyId)
        {
            TempData["Error"] = "Kullanıcı bulunamadı veya bu mağazaya ait değil.";
            return RedirectToAction(nameof(Index));
        }

        var targetRoles = await _userManager.GetRolesAsync(targetUser);
        if (targetRoles.Any(AppRoles.IsPlatformAdminRole))
        {
            TempData["Error"] = "Platform yöneticisi hesapları buradan düzenlenemez.";
            return RedirectToAction(nameof(Index));
        }

        if (!isSuperAdmin && !targetRoles.Contains(AppRoles.Cashier))
        {
            TempData["Error"] = "Kendi yönetici bilgilerinizi 'Hesap & Şifre Ayarları' sayfasından güncelleyebilirsiniz.";
            return RedirectToAction(nameof(Index));
        }

        if (targetUser.Id == currentUserId && !model.IsActive)
        {
            TempData["Error"] = "Kendi hesabınızı pasife alamazsınız.";
            return RedirectToAction(nameof(Index));
        }

        var newEmail = model.Email.Trim();

        // E-posta değişikliği kontrolü (UserName = Email olarak senkronize edilir)
        if (!string.Equals(targetUser.Email, newEmail, StringComparison.OrdinalIgnoreCase))
        {
            var existingByEmail = await _userManager.FindByEmailAsync(newEmail);
            if (existingByEmail != null && existingByEmail.Id != targetUser.Id)
            {
                TempData["Error"] = $"'{newEmail}' e-posta adresi başka bir hesap tarafından kullanılıyor.";
                return RedirectToAction(nameof(Index));
            }

            var setEmailResult = await _userManager.SetEmailAsync(targetUser, newEmail);
            if (!setEmailResult.Succeeded)
            {
                TempData["Error"] = TranslateIdentityErrors(setEmailResult);
                return RedirectToAction(nameof(Index));
            }

            var setUserNameResult = await _userManager.SetUserNameAsync(targetUser, newEmail);
            if (!setUserNameResult.Succeeded)
            {
                TempData["Error"] = TranslateIdentityErrors(setUserNameResult);
                return RedirectToAction(nameof(Index));
            }
        }

        var rawPhoneDigits = new string((model.PhoneNumber ?? string.Empty).Where(char.IsDigit).ToArray());
        if (rawPhoneDigits.Length != 11 || !rawPhoneDigits.StartsWith('0'))
        {
            TempData["Error"] = "Telefon numarası 0 ile başlayan 11 rakamdan oluşmalıdır (Örn: 0532 123 45 67).";
            return RedirectToAction(nameof(Index));
        }
        var formattedPhone = $"{rawPhoneDigits[..4]} {rawPhoneDigits[4..7]} {rawPhoneDigits[7..9]} {rawPhoneDigits[9..11]}";

        targetUser.FullName = model.FullName.Trim();
        targetUser.PhoneNumber = formattedPhone;
        targetUser.IsActive = model.IsActive;

        var updateResult = await _userManager.UpdateAsync(targetUser);
        if (!updateResult.Succeeded)
        {
            TempData["Error"] = TranslateIdentityErrors(updateResult);
            return RedirectToAction(nameof(Index));
        }

        // İsteğe bağlı şifre sıfırlama
        var passwordUpdated = false;
        if (!string.IsNullOrWhiteSpace(model.NewPassword))
        {
            var resetToken = await _userManager.GeneratePasswordResetTokenAsync(targetUser);
            var resetResult = await _userManager.ResetPasswordAsync(targetUser, resetToken, model.NewPassword);
            if (!resetResult.Succeeded)
            {
                TempData["Error"] = "Bilgiler kaydedildi ancak şifre güncellenemedi: " + TranslateIdentityErrors(resetResult);
                return RedirectToAction(nameof(Index));
            }
            passwordUpdated = true;
        }

        if (!targetUser.IsActive || passwordUpdated)
        {
            await _userManager.UpdateSecurityStampAsync(targetUser);
        }

        TempData["Success"] = passwordUpdated
            ? $"'{targetUser.FullName}' kullanıcısının bilgileri ve şifresi güncellendi."
            : $"'{targetUser.FullName}' kullanıcısının bilgileri güncellendi.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(string id)
    {
        if (!_tenantService.HasTenant)
        {
            TempData["Error"] = "Aktif mağaza bağlamı bulunamadı.";
            return RedirectToAction("Index", "Home");
        }

        var companyId = _tenantService.RequiredCompanyId;
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var isSuperAdmin = _tenantService.IsSuperAdmin;

        var targetUser = await _userManager.FindByIdAsync(id);
        if (targetUser == null || targetUser.CompanyId != companyId)
        {
            TempData["Error"] = "Kullanıcı bulunamadı veya bu mağazaya ait değil.";
            return RedirectToAction(nameof(Index));
        }

        if (targetUser.Id == currentUserId)
        {
            TempData["Error"] = "Kendi hesabınızı pasife alamazsınız.";
            return RedirectToAction(nameof(Index));
        }

        var targetRoles = await _userManager.GetRolesAsync(targetUser);
        if (targetRoles.Any(AppRoles.IsPlatformAdminRole) || (!isSuperAdmin && !targetRoles.Contains(AppRoles.Cashier)))
        {
            TempData["Error"] = "Bu hesabın durumunu değiştirme yetkiniz yok.";
            return RedirectToAction(nameof(Index));
        }

        targetUser.IsActive = !targetUser.IsActive;
        await _userManager.UpdateAsync(targetUser);
        await _userManager.UpdateSecurityStampAsync(targetUser);

        TempData["Success"] = targetUser.IsActive
            ? $"'{targetUser.FullName}' hesabı tekrar aktif edildi."
            : $"'{targetUser.FullName}' hesabı pasife alındı ve oturumu sonlandırıldı.";

        return RedirectToAction(nameof(Index));
    }

    private static string TranslateIdentityErrors(IdentityResult result)
    {
        var messages = result.Errors.Select(e => e.Code switch
        {
            "DuplicateUserName" => "Bu kullanıcı adı zaten kullanılıyor.",
            "DuplicateEmail" => "Bu e-posta adresi zaten kullanılıyor.",
            "InvalidUserName" => "Kullanıcı adı geçersiz karakterler içeriyor.",
            "InvalidEmail" => "Geçerli bir e-posta adresi giriniz.",
            "PasswordTooShort" => "Şifre en az 6 karakter olmalıdır.",
            "PasswordRequiresDigit" => "Şifre en az bir rakam (0-9) içermelidir.",
            "PasswordRequiresLower" => "Şifre en az bir küçük harf (a-z) içermelidir.",
            _ => e.Description
        });

        return string.Join(" ", messages);
    }
}
