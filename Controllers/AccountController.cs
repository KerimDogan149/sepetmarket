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

public class AccountController : Controller
{
    private readonly SignInManager<AppUser> _signInManager;
    private readonly UserManager<AppUser> _userManager;
    private readonly AppDbContext _context;
    private readonly ITenantService _tenantService;
    private readonly IAdminAuditService _auditService;

    public AccountController(
        SignInManager<AppUser> signInManager,
        UserManager<AppUser> userManager,
        AppDbContext context,
        ITenantService tenantService,
        IAdminAuditService auditService)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _context = context;
        _tenantService = tenantService;
        _auditService = auditService;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            if (_tenantService.IsSuperAdmin && !_tenantService.IsImpersonating)
            {
                return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
            }
            return RedirectToAction("Index", "Home");
        }

        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var identifier = model.Email.Trim();
        var user = await _userManager.FindByEmailAsync(identifier);

        if (user == null || !user.IsActive)
        {
            if (user != null)
            {
                var inactiveRoles = await _userManager.GetRolesAsync(user);
                if (inactiveRoles.Any(AppRoles.IsPlatformAdminRole))
                {
                    await _auditService.LogAsync(new AdminAuditEntry
                    {
                        Category = AuditCategories.Auth,
                        Action = "LoginFailed",
                        Severity = AuditSeverities.Warning,
                        Summary = $"Pasif platform yöneticisi hesabı ({user.Email}) ile giriş denemesi reddedildi.",
                        ActorUserId = user.Id,
                        ActorName = user.FullName,
                        ActorEmail = user.Email ?? identifier,
                        ActorRole = inactiveRoles.FirstOrDefault(AppRoles.IsPlatformAdminRole) ?? AppRoles.SuperAdmin
                    });
                }
            }

            ModelState.AddModelError(string.Empty, "Geçersiz e-posta/şifre veya pasif kullanıcı hesabı.");
            return View(model);
        }

        var roles = await _userManager.GetRolesAsync(user);
        var isSystemOwner = roles.Contains(AppRoles.SystemOwner);
        var isPlatformAdmin = isSystemOwner || roles.Contains(AppRoles.SuperAdmin);
        var primaryAdminRole = isSystemOwner ? AppRoles.SystemOwner : AppRoles.SuperAdmin;

        // Mağaza kullanıcıları için bağlı olduğu mağazanın aktiflik ve abonelik kontrolü
        if (!isPlatformAdmin)
        {
            if (!user.CompanyId.HasValue || user.CompanyId.Value <= 0)
            {
                ModelState.AddModelError(string.Empty, "Hesabınız herhangi bir mağazaya tanımlı değil. Sistem yöneticisi ile iletişime geçiniz.");
                return View(model);
            }

            var company = await _context.Companies
                .FirstOrDefaultAsync(c => c.Id == user.CompanyId.Value);

            if (company == null)
            {
                ModelState.AddModelError(string.Empty, "Bağlı olduğunuz mağaza kaydı bulunamadı. Sistem yöneticisi ile iletişime geçiniz.");
                return View(model);
            }

            if (company.SubscriptionEndDate.HasValue && company.SubscriptionEndDate.Value.Date < DateTime.Today)
            {
                if (company.IsActive)
                {
                    company.IsActive = false;
                    company.UpdatedAt = DateTime.Now;
                    await _context.SaveChangesAsync();
                }

                ModelState.AddModelError(
                    string.Empty,
                    company.IsTrial
                        ? "Mağazanızın deneme süresi dolduğu için hesabınız otomatik pasife alınmıştır. Abonelik başlatmak için sistem yöneticisi ile iletişime geçiniz."
                        : "Mağazanızın abonelik süresi dolduğu için hesabınız otomatik pasife alınmıştır. Sistem yöneticisi ile iletişime geçiniz.");
                return View(model);
            }

            if (!company.IsActive)
            {
                ModelState.AddModelError(string.Empty, "Bağlı olduğunuz mağaza hesabı şu anda pasif durumdadır. Sistem yöneticisi ile iletişime geçiniz.");
                return View(model);
            }
        }

        // Eski inceleme cookie'si varsa temizle
        _tenantService.ClearImpersonatedCompany();

        var result = await _signInManager.PasswordSignInAsync(
            user.UserName!,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: false);

        if (result.Succeeded)
        {
            if (isPlatformAdmin)
            {
                await _auditService.LogAsync(new AdminAuditEntry
                {
                    Category = AuditCategories.Auth,
                    Action = "LoginSuccess",
                    Severity = AuditSeverities.Info,
                    Summary = $"{user.FullName} ({primaryAdminRole}) sisteme giriş yaptı.",
                    ActorUserId = user.Id,
                    ActorName = user.FullName,
                    ActorEmail = user.Email ?? identifier,
                    ActorRole = primaryAdminRole
                });
            }

            if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            {
                return Redirect(model.ReturnUrl);
            }

            if (isPlatformAdmin)
            {
                return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
            }

            return RedirectToAction("Index", "Home");
        }

        if (isPlatformAdmin)
        {
            await _auditService.LogAsync(new AdminAuditEntry
            {
                Category = AuditCategories.Auth,
                Action = "LoginFailed",
                Severity = AuditSeverities.Warning,
                Summary = $"{user.Email} ({primaryAdminRole}) hesabına hatalı şifre ile giriş denemesi yapıldı.",
                ActorUserId = user.Id,
                ActorName = user.FullName,
                ActorEmail = user.Email ?? identifier,
                ActorRole = primaryAdminRole
            });
        }

        ModelState.AddModelError(string.Empty, "E-posta adresi veya şifre hatalı.");
        return View(model);
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Profile()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction(nameof(Login));
        }

        var roles = await _userManager.GetRolesAsync(user);
        var isSystemOwner = roles.Contains(AppRoles.SystemOwner);
        var isSuperAdmin = roles.Contains(AppRoles.SuperAdmin);
        var isCompanyAdmin = roles.Contains(AppRoles.CompanyAdmin);

        var companyName = "Sistem Yönetimi";
        if (user.CompanyId.HasValue)
        {
            companyName = await _context.Companies
                .AsNoTracking()
                .Where(c => c.Id == user.CompanyId.Value)
                .Select(c => c.Name)
                .FirstOrDefaultAsync() ?? "SepetMarket";
        }

        var vm = new AccountProfileViewModel
        {
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            PhoneNumber = user.PhoneNumber ?? string.Empty,
            CompanyName = companyName,
            RoleDisplayName = isSystemOwner
                ? "Sistem Kurucusu (SystemOwner)"
                : (isSuperAdmin
                    ? "SuperAdmin"
                    : (isCompanyAdmin ? "Mağaza Yöneticisi (CompanyAdmin)" : "Kasiyer (Cashier)")),
            CanEditIdentityInfo = isCompanyAdmin || isSuperAdmin || isSystemOwner
        };

        return View(vm);
    }

    [HttpPost]
    [Authorize(Roles = AppRoles.CompanyManagers)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProfile(AccountProfileViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction(nameof(Login));
        }

        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage
                ?? "Lütfen hesap bilgilerini kontrol ediniz.";
            TempData["Error"] = firstError;
            return RedirectToAction(nameof(Profile));
        }

        var newEmail = model.Email.Trim();

        if (!string.Equals(user.Email, newEmail, StringComparison.OrdinalIgnoreCase))
        {
            var existingByEmail = await _userManager.FindByEmailAsync(newEmail);
            if (existingByEmail != null && existingByEmail.Id != user.Id)
            {
                TempData["Error"] = $"'{newEmail}' e-posta adresi sistemde zaten kullanılıyor.";
                return RedirectToAction(nameof(Profile));
            }

            var emailResult = await _userManager.SetEmailAsync(user, newEmail);
            if (!emailResult.Succeeded)
            {
                TempData["Error"] = TranslateIdentityErrors(emailResult);
                return RedirectToAction(nameof(Profile));
            }

            var userNameResult = await _userManager.SetUserNameAsync(user, newEmail);
            if (!userNameResult.Succeeded)
            {
                TempData["Error"] = TranslateIdentityErrors(userNameResult);
                return RedirectToAction(nameof(Profile));
            }
        }

        var rawPhoneDigits = new string((model.PhoneNumber ?? string.Empty).Where(char.IsDigit).ToArray());
        if (rawPhoneDigits.Length != 11 || !rawPhoneDigits.StartsWith('0'))
        {
            TempData["Error"] = "Telefon numarası 0 ile başlayan 11 rakamdan oluşmalıdır (Örn: 0532 123 45 67).";
            return RedirectToAction(nameof(Profile));
        }
        var formattedPhone = $"{rawPhoneDigits[..4]} {rawPhoneDigits[4..7]} {rawPhoneDigits[7..9]} {rawPhoneDigits[9..11]}";

        user.FullName = model.FullName.Trim();
        user.PhoneNumber = formattedPhone;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            TempData["Error"] = TranslateIdentityErrors(updateResult);
            return RedirectToAction(nameof(Profile));
        }

        // Oturumu koparmadan güncel e-posta/claim'lerle Cookie'yi tazele
        await _signInManager.RefreshSignInAsync(user);

        TempData["Success"] = "Hesap bilgileriniz başarıyla güncellendi.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction(nameof(Login));
        }

        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage
                ?? "Lütfen şifre alanlarını kontrol ediniz.";
            TempData["Error"] = firstError;
            return RedirectToAction(nameof(Profile));
        }

        var result = await _userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
        if (!result.Succeeded)
        {
            TempData["Error"] = TranslateIdentityErrors(result);
            return RedirectToAction(nameof(Profile));
        }

        await _signInManager.RefreshSignInAsync(user);

        if (_tenantService.IsSuperAdmin)
        {
            await _auditService.LogAsync(new AdminAuditEntry
            {
                Category = AuditCategories.Auth,
                Action = "OwnPasswordChanged",
                Severity = AuditSeverities.Warning,
                Summary = $"{user.FullName} kendi hesap şifresini değiştirdi.",
                TargetEntityId = user.Id
            });
        }

        TempData["Success"] = "Şifreniz başarıyla değiştirildi.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        if (_tenantService.IsSuperAdmin)
        {
            var currentUser = await _userManager.GetUserAsync(User);
            await _auditService.LogAsync(new AdminAuditEntry
            {
                Category = AuditCategories.Auth,
                Action = "Logout",
                Severity = AuditSeverities.Info,
                Summary = $"{currentUser?.FullName ?? User.Identity?.Name} sistemden çıkış yaptı."
            });
        }

        _tenantService.ClearImpersonatedCompany();
        await _signInManager.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied()
    {
        return View();
    }

    private static string TranslateIdentityErrors(IdentityResult result)
    {
        var messages = result.Errors.Select(e => e.Code switch
        {
            "PasswordMismatch" => "Mevcut şifreniz hatalı.",
            "PasswordTooShort" => "Şifre en az 6 karakter olmalıdır.",
            "PasswordRequiresDigit" => "Şifre en az bir rakam (0-9) içermelidir.",
            "PasswordRequiresLower" => "Şifre en az bir küçük harf (a-z) içermelidir.",
            "DuplicateUserName" => "Bu kullanıcı adı zaten kullanılıyor.",
            "DuplicateEmail" => "Bu e-posta adresi zaten kullanılıyor.",
            "InvalidUserName" => "Kullanıcı adı geçersiz karakterler içeriyor.",
            _ => e.Description
        });

        return string.Join(" ", messages);
    }
}
