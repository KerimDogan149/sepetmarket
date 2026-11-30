namespace SepetMarket.Constants;

/// <summary>
/// ASP.NET Core Identity Authorization (Yetkilendirme) rol sabitleri ve Tenant Claim anahtarları.
/// </summary>
public static class AppRoles
{
    /// <summary>
    /// En üst sistem kurucusu (denetim kayıtları ve ortak/SuperAdmin yönetimi yalnızca bu roldedir).
    /// </summary>
    public const string SystemOwner = "SystemOwner";

    /// <summary>
    /// Platform yöneticisi / satış ortağı (mağaza ve mağaza kullanıcılarını yönetir; kurucu denetim kayıtlarını göremez).
    /// </summary>
    public const string SuperAdmin = "SuperAdmin";

    public const string CompanyAdmin = "CompanyAdmin";
    public const string Cashier = "Cashier";

    /// <summary>
    /// Admin Area (SaaS Kontrol Merkezi) genel ekranlarına erişebilen platform rolleri.
    /// </summary>
    public const string PlatformAdmins = $"{SystemOwner},{SuperAdmin}";

    /// <summary>
    /// Mağaza içi yönetim ekranlarına erişebilen roller (Mağaza Yöneticisi ve inceleme modundaki Platform Yöneticileri).
    /// </summary>
    public const string CompanyManagers = $"{CompanyAdmin},{SuperAdmin},{SystemOwner}";

    public static bool IsPlatformAdminRole(string? role)
        => string.Equals(role, SystemOwner, StringComparison.Ordinal)
           || string.Equals(role, SuperAdmin, StringComparison.Ordinal);
}

public static class TenantClaimTypes
{
    public const string CompanyId = "CompanyId";
    public const string CompanyName = "CompanyName";
    public const string CompanyCode = "CompanyCode";
    public const string FullName = "FullName";

    /// <summary>
    /// Sistem sahibinin (SuperAdmin) bir mağazayı inceleme/yönetme modunda kullandığı HttpOnly Cookie adı.
    /// </summary>
    public const string ImpersonationCookieName = "SepetMarket.ActiveCompanyId";
}
