using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SepetMarket.Models.Enums;

namespace SepetMarket.Models.Entities;

public class Sale : BaseEntity
{
    [Required]
    [MaxLength(30)]
    public string ReceiptNo { get; set; } = string.Empty;

    public DateTime SaleDate { get; set; } = DateTime.Now;

    /// <summary>
    /// İndirim öncesi ara toplam
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal SubTotal { get; set; }

    /// <summary>
    /// Uygulanan genel indirim tutarı
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal DiscountAmount { get; set; }

    /// <summary>
    /// Müşteriden tahsil edilen net toplam tutar (SubTotal - DiscountAmount)
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal TotalAmount { get; set; }

    /// <summary>
    /// Nakit ödenen kısım (Nakit ve Parçalı ödemeler için)
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal CashPaid { get; set; }

    /// <summary>
    /// Kredi kartı ile ödenen kısım (Kart ve Parçalı ödemeler için)
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal CardPaid { get; set; }

    /// <summary>
    /// Parçalı ödeme kalemlerinin dökümü (Örn: 1. Kart: 150₺, 2. Kart: 100₺, Nakit: 50₺)
    /// </summary>
    public string? SplitDetails { get; set; }

    [MaxLength(500)]
    public string? SaleNote { get; set; }

    [Required]
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;

    /// <summary>
    /// Fiş iptal/iade edildi mi?
    /// </summary>
    public bool IsCancelled { get; set; } = false;

    public DateTime? CancelledAt { get; set; }

    [MaxLength(250)]
    public string? CancelReason { get; set; }

    /// <summary>
    /// Satışı gerçekleştiren kasiyer/kullanıcı
    /// </summary>
    public string? AppUserId { get; set; }
    public AppUser? AppUser { get; set; }

    /// <summary>
    /// Cari / Veresiye satışlarda ilişkili müşteri
    /// </summary>
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    // Navigation Property
    public ICollection<SaleItem> SaleItems { get; set; } = new List<SaleItem>();
}

