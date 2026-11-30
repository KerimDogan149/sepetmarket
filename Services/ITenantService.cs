namespace SepetMarket.Services;

/// <summary>
/// Aktif HTTP isteğinin bağlı olduğu mağaza (Tenant / Company) bağlamını çözen Scoped servis.
/// </summary>
public interface ITenantService
{
    /// <summary>
    /// Aktif mağazanın CompanyId değeri.
    /// Sistem sahibi (SuperAdmin) herhangi bir mağazayı incelemiyorsa veya HTTP bağlamı yoksa null döner.
    /// </summary>
    int? CompanyId { get; }

    /// <summary>
    /// EF Core Global Query Filter için her zaman int dönen özellik (aktif mağaza yoksa 0).
    /// </summary>
    int RequiredCompanyId { get; }

    /// <summary>
    /// Aktif kullanıcının geçerli bir mağaza bağlamı var mı?
    /// </summary>
    bool HasTenant { get; }

    /// <summary>
    /// Aktif kullanıcı en üst kurucu (SystemOwner) rolünde mi?
    /// </summary>
    bool IsSystemOwner { get; }

    /// <summary>
    /// Aktif kullanıcı platform yöneticisi (SystemOwner veya SuperAdmin) rolünde mi?
    /// </summary>
    bool IsSuperAdmin { get; }

    /// <summary>
    /// SuperAdmin şu anda bir mağazanın ekranını inceleme/yönetme modunda mı?
    /// </summary>
    bool IsImpersonating { get; }

    /// <summary>
    /// Claim'den okunan mağaza adı (SuperAdmin inceleme modunda değilse fallback verir).
    /// </summary>
    string CompanyName { get; }

    /// <summary>
    /// SuperAdmin'in belirli bir mağaza bağlamına geçiş yapmasını sağlar (HttpOnly Cookie).
    /// </summary>
    void SetImpersonatedCompany(int companyId);

    /// <summary>
    /// SuperAdmin'in mağaza inceleme modundan çıkıp sistem paneline dönmesini sağlar.
    /// </summary>
    void ClearImpersonatedCompany();
}
