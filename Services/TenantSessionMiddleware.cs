using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models.Entities;

namespace SepetMarket.Services;

/// <summary>
/// Oturumu açık mağaza kullanıcılarının aktiflik, mağaza durumu ve CompanyId claim bütünlüğünü doğrular.
/// - Bir mağaza veya kasiyer pasif edildiğinde mevcut açık oturumları anında sonlandırır.
/// - Eski oturum cookie'lerinde CompanyId claim'i eksikse oturumu otomatik tazeler.
/// </summary>
public class TenantSessionMiddleware
{
    private readonly RequestDelegate _next;

    public TenantSessionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        ITenantService tenantService,
        AppDbContext dbContext,
        UserManager<AppUser> userManager,
        SignInManager<AppUser> signInManager)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (context.User.Identity?.IsAuthenticated == true
            && !path.StartsWith("/Account", StringComparison.OrdinalIgnoreCase))
        {
            var isPlatformAdmin = context.User.IsInRole(AppRoles.SystemOwner)
                || context.User.IsInRole(AppRoles.SuperAdmin);

            var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!string.IsNullOrEmpty(userId))
            {
                if (isPlatformAdmin)
                {
                    // Kurucu tarafından pasife alınan bir SuperAdmin oturumu anında sonlandırılır
                    var adminActive = await dbContext.Users
                        .AsNoTracking()
                        .Where(u => u.Id == userId)
                        .Select(u => (bool?)u.IsActive)
                        .FirstOrDefaultAsync();

                    if (adminActive != true)
                    {
                        tenantService.ClearImpersonatedCompany();
                        await signInManager.SignOutAsync();
                        context.Response.Redirect("/Account/Login");
                        return;
                    }

                    await _next(context);
                    return;
                }

                var userState = await dbContext.Users
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => new
                    {
                        u.IsActive,
                        u.CompanyId,
                        CompanyIsActive = u.Company != null && u.Company.IsActive,
                        CompanySubEnd = u.Company != null ? u.Company.SubscriptionEndDate : null
                    })
                    .FirstOrDefaultAsync();

                var isExpired = userState?.CompanySubEnd.HasValue == true
                    && userState.CompanySubEnd.Value.Date < DateTime.Today;

                if (isExpired && userState!.CompanyId.HasValue && userState.CompanyIsActive)
                {
                    await dbContext.Companies
                        .Where(c => c.Id == userState.CompanyId.Value && c.IsActive)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(c => c.IsActive, false)
                            .SetProperty(c => c.UpdatedAt, DateTime.Now));
                }

                var isInvalid = userState == null
                    || !userState.IsActive
                    || !userState.CompanyId.HasValue
                    || !userState.CompanyIsActive
                    || isExpired;

                if (isInvalid)
                {
                    await signInManager.SignOutAsync();
                    context.Response.Redirect("/Account/Login");
                    return;
                }

                // Eski cookie'de CompanyId claim'i yoksa veya mağaza değiştiyse oturumu otomatik tazele
                if (!tenantService.HasTenant || tenantService.CompanyId != userState!.CompanyId)
                {
                    var fullUser = await userManager.FindByIdAsync(userId);
                    if (fullUser != null)
                    {
                        await signInManager.RefreshSignInAsync(fullUser);
                        if (HttpMethods.IsGet(context.Request.Method))
                        {
                            context.Response.Redirect(context.Request.Path + context.Request.QueryString);
                            return;
                        }
                    }
                }
            }
        }

        await _next(context);
    }
}
