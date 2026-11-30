using System.ComponentModel.DataAnnotations;
using SepetMarket.Models.ViewModels;

namespace SepetMarket.Areas.Admin.Models;

// =========================================================
// 1. SaaS Dashboard ViewModel (Ticari gizliliğe uygun: Ciro/₺ yerine Aktivite, Kapasite & Abonelik)
// =========================================================
public class AdminDashboardViewModel
{
    public int TotalCompanies { get; set; }
    public int ActiveCompanies { get; set; }
    public int PassiveCompanies { get; set; }
    public int TrialCompanies { get; set; }
    public int ExpiringSoonCompanies { get; set; }
    public int ExpiredCompanies { get; set; }

    public int TotalUsers { get; set; }
    public int ActiveUsers { get; set; }
    public int TotalProducts { get; set; }

    public int ActiveCompaniesToday { get; set; }
    public int ActiveCompaniesLast7Days { get; set; }
    public int InactiveCompanies14Days { get; set; }
    public int TodayTotalTransactionCount { get; set; }

    public List<AdminCompanySummaryItem> MostActiveCompanies { get; set; } = new();
    public List<AdminCompanySummaryItem> RecentCompanies { get; set; } = new();
    public List<AdminCompanySummaryItem> AttentionCompanies { get; set; } = new();
}

public class AdminCompanySummaryItem
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? City { get; set; }
    public string? District { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SubscriptionStartDate { get; set; }
    public DateTime? SubscriptionEndDate { get; set; }
    public bool IsTrial { get; set; }
    public int UserCount { get; set; }
    public int ProductCount { get; set; }
    public int TransactionCount { get; set; }
    public int TodayTransactionCount { get; set; }
    public DateTime? LastActivityAt { get; set; }

    public bool IsSubscriptionExpired => SubscriptionEndDate.HasValue && SubscriptionEndDate.Value.Date < DateTime.Today;
}

// =========================================================
// 2. Mağaza (Company) Yönetimi ViewModels
// =========================================================
public class AdminCompaniesIndexViewModel
{
    public string? Search { get; set; }
    public string StatusFilter { get; set; } = "all"; // all, active, trial, passive, expired
    public bool SortByExpiry { get; set; }

    public int TotalCount { get; set; }
    public int ActiveCount { get; set; }
    public int PassiveCount { get; set; }
    public int TrialCount { get; set; }
    public int TotalUsersAcrossCompanies { get; set; }

    public PagedResult<AdminCompanySummaryItem> PagedCompanies { get; set; } = new();
    public List<AdminCompanySummaryItem> Companies => PagedCompanies.Items;
}

public class CreateCompanyViewModel
{
    [Required(ErrorMessage = "Mağaza adı zorunludur.")]
    [MinLength(2, ErrorMessage = "Mağaza adı en az 2 karakter olmalıdır.")]
    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(40)]
    public string? Code { get; set; }

    [Required(ErrorMessage = "Mağaza telefon numarası zorunludur.")]
    [RegularExpression(@"^0\d{3}\s?\d{3}\s?\d{2}\s?\d{2}$", ErrorMessage = "Geçerli bir mağaza telefon numarası giriniz (Örn: 0212 555 00 00 veya 0532 123 45 67).")]
    [MaxLength(20)]
    public string Phone { get; set; } = string.Empty;

    [Required(ErrorMessage = "İl seçimi zorunludur.")]
    [MaxLength(60)]
    public string City { get; set; } = string.Empty;

    [Required(ErrorMessage = "İlçe seçimi zorunludur.")]
    [MaxLength(80)]
    public string District { get; set; } = string.Empty;

    [Required(ErrorMessage = "Mahalle ve açık adres zorunludur.")]
    [MinLength(5, ErrorMessage = "Açık adres en az 5 karakter olmalıdır.")]
    [MaxLength(300)]
    public string Address { get; set; } = string.Empty;

    [MaxLength(30)]
    [RegularExpression(@"^(\d{10,11})?$", ErrorMessage = "Vergi No 10 hane, TC Kimlik No 11 hane rakam olmalıdır.")]
    public string? TaxNumber { get; set; }

    [MaxLength(100)]
    public string? TaxOffice { get; set; }

    [Required(ErrorMessage = "Fiş üst başlığı zorunludur.")]
    [MinLength(2, ErrorMessage = "Fiş üst başlığı en az 2 karakter olmalıdır.")]
    [MaxLength(150)]
    public string ReceiptHeader { get; set; } = string.Empty;

    [Required(ErrorMessage = "Fiş alt notu zorunludur.")]
    [MinLength(3, ErrorMessage = "Fiş alt notu en az 3 karakter olmalıdır.")]
    [MaxLength(250)]
    public string ReceiptFooter { get; set; } = "Bizi tercih ettiğiniz için teşekkür ederiz.";

    [Required(ErrorMessage = "Fiş alt bilgi satırı zorunludur.")]
    [MinLength(3, ErrorMessage = "Fiş alt bilgi satırı en az 3 karakter olmalıdır.")]
    [MaxLength(200)]
    public string ReceiptSubFooter { get; set; } = "MALİ DEĞERİ YOKTUR - BİLGİ FİŞİDİR";

    [Required(ErrorMessage = "Abonelik başlangıç tarihi zorunludur.")]
    public DateTime? SubscriptionStartDate { get; set; }

    [Required(ErrorMessage = "Abonelik bitiş tarihi zorunludur.")]
    public DateTime? SubscriptionEndDate { get; set; }

    public bool IsTrial { get; set; }

    // İlk Mağaza Yöneticisi (CompanyAdmin) bilgileri
    [Required(ErrorMessage = "Yönetici Ad Soyad zorunludur.")]
    [MinLength(3, ErrorMessage = "Yönetici Ad Soyad en az 3 karakter olmalıdır.")]
    [MaxLength(100)]
    public string AdminFullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Yönetici e-posta adresi zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi giriniz.")]
    public string AdminEmail { get; set; } = string.Empty;

    [Required(ErrorMessage = "Yönetici telefonu zorunludur.")]
    [RegularExpression(@"^0\d{3}\s?\d{3}\s?\d{2}\s?\d{2}$", ErrorMessage = "Geçerli bir yönetici telefon numarası giriniz (Örn: 0532 123 45 67).")]
    public string AdminPhone { get; set; } = string.Empty;

    [Required(ErrorMessage = "Yönetici şifresi zorunludur.")]
    [MinLength(6, ErrorMessage = "Şifre en az 6 karakter olmalıdır.")]
    [RegularExpression(@"^(?=.*[a-z])(?=.*\d).{6,}$", ErrorMessage = "Şifre en az 6 karakter, en az 1 küçük harf ve 1 rakam içermelidir.")]
    public string AdminPassword { get; set; } = string.Empty;
}

public class EditCompanyViewModel
{
    [Required]
    public int Id { get; set; }

    [Required(ErrorMessage = "Mağaza adı zorunludur.")]
    [MinLength(2, ErrorMessage = "Mağaza adı en az 2 karakter olmalıdır.")]
    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(40)]
    public string? Code { get; set; }

    [Required(ErrorMessage = "Mağaza telefon numarası zorunludur.")]
    [RegularExpression(@"^0\d{3}\s?\d{3}\s?\d{2}\s?\d{2}$", ErrorMessage = "Geçerli bir mağaza telefon numarası giriniz (Örn: 0212 555 00 00).")]
    [MaxLength(20)]
    public string Phone { get; set; } = string.Empty;

    [MaxLength(60)]
    public string? City { get; set; }

    [MaxLength(80)]
    public string? District { get; set; }

    [MaxLength(300)]
    public string? Address { get; set; }

    [MaxLength(30)]
    public string? TaxNumber { get; set; }

    [MaxLength(100)]
    public string? TaxOffice { get; set; }

    [MaxLength(150)]
    public string? ReceiptHeader { get; set; }

    [MaxLength(250)]
    public string? ReceiptFooter { get; set; }

    [MaxLength(200)]
    public string? ReceiptSubFooter { get; set; }

    public DateTime? SubscriptionStartDate { get; set; }

    public DateTime? SubscriptionEndDate { get; set; }

    public bool IsTrial { get; set; }

    public bool IsActive { get; set; }
}

public class AdminCompanyDetailsViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? City { get; set; }
    public string? District { get; set; }
    public string? Address { get; set; }
    public string? TaxNumber { get; set; }
    public string? TaxOffice { get; set; }
    public string? ReceiptHeader { get; set; }
    public string? ReceiptFooter { get; set; }
    public string? ReceiptSubFooter { get; set; }
    public DateTime? SubscriptionStartDate { get; set; }
    public DateTime? SubscriptionEndDate { get; set; }
    public bool IsTrial { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }

    public int CategoryCount { get; set; }
    public int ProductCount { get; set; }
    public int ActiveProductCount { get; set; }
    public int TransactionCount { get; set; }
    public int TodayTransactionCount { get; set; }
    public int Last7DaysTransactionCount { get; set; }
    public DateTime? LastActivityAt { get; set; }

    public List<AdminGlobalUserItem> Users { get; set; } = new();
}

// =========================================================
// 3. Global Kullanıcı Yönetimi ViewModels
// =========================================================
public class AdminUsersIndexViewModel
{
    public string? Search { get; set; }
    public int? CompanyIdFilter { get; set; }
    public string RoleFilter { get; set; } = "all";

    public int TotalUsers { get; set; }
    public int ActiveUsers { get; set; }
    public int CompanyAdminCount { get; set; }
    public int CashierCount { get; set; }
    public bool IsSystemOwnerView { get; set; }

    public List<AdminCompanyDropdownItem> Companies { get; set; } = new();
    public PagedResult<AdminGlobalUserItem> PagedUsers { get; set; } = new();
    public List<AdminGlobalUserItem> Users => PagedUsers.Items;
}

public class AdminCompanyDropdownItem
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public class AdminGlobalUserItem
{
    public string Id { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public int? CompanyId { get; set; }
    public string CompanyName { get; set; } = "Sistem Yönetimi";
    public string Role { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool IsCurrentUser { get; set; }
}

public class AdminCreateUserViewModel
{
    public int? CompanyId { get; set; }

    [Required(ErrorMessage = "Rol seçimi zorunludur.")]
    public string Role { get; set; } = "Cashier";

    [Required(ErrorMessage = "Ad Soyad zorunludur.")]
    [MinLength(3, ErrorMessage = "Ad Soyad en az 3 karakter olmalıdır.")]
    [MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-posta adresi zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi giriniz.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Telefon numarası zorunludur.")]
    [RegularExpression(@"^0\d{3}\s?\d{3}\s?\d{2}\s?\d{2}$", ErrorMessage = "Geçerli bir telefon numarası giriniz (Örn: 0532 123 45 67).")]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre zorunludur.")]
    [MinLength(6, ErrorMessage = "Şifre en az 6 karakter olmalıdır.")]
    public string Password { get; set; } = string.Empty;
}

public class AdminEditUserViewModel
{
    [Required]
    public string Id { get; set; } = string.Empty;

    public int? CompanyId { get; set; }

    [Required(ErrorMessage = "Rol seçimi zorunludur.")]
    public string Role { get; set; } = "Cashier";

    [Required(ErrorMessage = "Ad Soyad zorunludur.")]
    [MinLength(3, ErrorMessage = "Ad Soyad en az 3 karakter olmalıdır.")]
    [MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-posta adresi zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi giriniz.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Telefon numarası zorunludur.")]
    [RegularExpression(@"^0\d{3}\s?\d{3}\s?\d{2}\s?\d{2}$", ErrorMessage = "Geçerli bir telefon numarası giriniz (Örn: 0532 123 45 67).")]
    public string PhoneNumber { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    [MinLength(6, ErrorMessage = "Yeni şifre en az 6 karakter olmalıdır.")]
    public string? NewPassword { get; set; }
}
