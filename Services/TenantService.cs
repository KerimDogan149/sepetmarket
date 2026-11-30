using SepetMarket.Constants;

namespace SepetMarket.Services;

public class TenantService : ITenantService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public TenantService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public bool IsSystemOwner
    {
        get
        {
            var user = _httpContextAccessor.HttpContext?.User;
            return user?.Identity?.IsAuthenticated == true && user.IsInRole(AppRoles.SystemOwner);
        }
    }

    public bool IsSuperAdmin
    {
        get
        {
            var user = _httpContextAccessor.HttpContext?.User;
            return user?.Identity?.IsAuthenticated == true
                && (user.IsInRole(AppRoles.SystemOwner) || user.IsInRole(AppRoles.SuperAdmin));
        }
    }

    public int? CompanyId
    {
        get
        {
            var httpContext = _httpContextAccessor.HttpContext;
            var user = httpContext?.User;

            if (user?.Identity?.IsAuthenticated != true)
            {
                return null;
            }

            // Platform yöneticileri (SystemOwner / SuperAdmin) için yalnızca açıkça seçilen inceleme cookie'si varsa CompanyId döner
            if (user.IsInRole(AppRoles.SystemOwner) || user.IsInRole(AppRoles.SuperAdmin))
            {
                if (httpContext!.Request.Cookies.TryGetValue(TenantClaimTypes.ImpersonationCookieName, out var cookieVal)
                    && int.TryParse(cookieVal, out var impersonatedId)
                    && impersonatedId > 0)
                {
                    return impersonatedId;
                }

                return null;
            }

            // Normal mağaza kullanıcıları (CompanyAdmin / Cashier) için Claim'den CompanyId oku
            var companyClaim = user.FindFirst(TenantClaimTypes.CompanyId)?.Value;
            if (int.TryParse(companyClaim, out var companyId) && companyId > 0)
            {
                return companyId;
            }

            return null;
        }
    }

    public int RequiredCompanyId => CompanyId ?? 0;

    public bool HasTenant => CompanyId.HasValue && CompanyId.Value > 0;

    public bool IsImpersonating => IsSuperAdmin && HasTenant;

    public string CompanyName
    {
        get
        {
            var user = _httpContextAccessor.HttpContext?.User;
            return user?.FindFirst(TenantClaimTypes.CompanyName)?.Value ?? "SepetMarket";
        }
    }

    public void SetImpersonatedCompany(int companyId)
    {
        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext == null || companyId <= 0)
        {
            return;
        }

        httpContext.Response.Cookies.Append(
            TenantClaimTypes.ImpersonationCookieName,
            companyId.ToString(),
            new CookieOptions
            {
                HttpOnly = true,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = httpContext.Request.IsHttps,
                Expires = DateTimeOffset.UtcNow.AddHours(8)
            });
    }

    public void ClearImpersonatedCompany()
    {
        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext == null)
        {
            return;
        }

        httpContext.Response.Cookies.Delete(TenantClaimTypes.ImpersonationCookieName);
    }
}
