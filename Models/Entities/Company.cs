using System.ComponentModel.DataAnnotations;

namespace SepetMarket.Models.Entities;

/// <summary>
/// Çoklu Mağaza (Multi-Tenant) yapısındaki her bir mağaza / işletme kaydı.
/// </summary>
public class Company
{
    [Key]
    public int Id { get; set; }

    [Required(ErrorMessage = "Mağaza adı zorunludur.")]
    [MaxLength(150, ErrorMessage = "Mağaza adı en fazla 150 karakter olabilir.")]
    [Display(Name = "Mağaza Adı")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Mağaza kodu zorunludur.")]
    [MaxLength(40, ErrorMessage = "Mağaza kodu en fazla 40 karakter olabilir.")]
    [Display(Name = "Mağaza Kodu")]
    public string Code { get; set; } = string.Empty;

    [MaxLength(30)]
    [Display(Name = "Telefon")]
    public string? Phone { get; set; }

    [MaxLength(60)]
    [Display(Name = "İl")]
    public string? City { get; set; }

    [MaxLength(80)]
    [Display(Name = "İlçe")]
    public string? District { get; set; }

    [MaxLength(300)]
    [Display(Name = "Açık Adres")]
    public string? Address { get; set; }

    [MaxLength(30)]
    [Display(Name = "Vergi / TC Kimlik No")]
    public string? TaxNumber { get; set; }

    [MaxLength(100)]
    [Display(Name = "Vergi Dairesi")]
    public string? TaxOffice { get; set; }

    [MaxLength(150)]
    [Display(Name = "Fiş Üst Başlığı")]
    public string? ReceiptHeader { get; set; }

    [MaxLength(250)]
    [Display(Name = "Fiş Alt Notu")]
    public string? ReceiptFooter { get; set; } = "Bizi tercih ettiğiniz için teşekkür ederiz.";

    [MaxLength(200)]
    [Display(Name = "Fiş Alt Bilgi Satırı")]
    public string? ReceiptSubFooter { get; set; } = "MALİ DEĞERİ YOKTUR - BİLGİ FİŞİDİR";

    [Display(Name = "Abonelik Başlangıç Tarihi")]
    public DateTime? SubscriptionStartDate { get; set; }

    [Display(Name = "Abonelik Bitiş Tarihi")]
    public DateTime? SubscriptionEndDate { get; set; }

    [Display(Name = "Deneme Sürümü")]
    public bool IsTrial { get; set; } = false;

    [Display(Name = "Aktif")]
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime? UpdatedAt { get; set; }

    // Navigation Properties
    public ICollection<AppUser> Users { get; set; } = new List<AppUser>();
}
