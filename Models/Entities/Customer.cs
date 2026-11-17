using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SepetMarket.Models.Entities;

public class Customer : BaseEntity
{
    [Required(ErrorMessage = "Müşteri / Cari adı soyadı zorunludur.")]
    [MaxLength(120)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? Phone { get; set; }

    [MaxLength(250)]
    public string? Address { get; set; }

    /// <summary>
    /// Müşterinin güncel toplam veresiye / cari borç bakiyesi
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal CurrentDebt { get; set; } = 0m;

    /// <summary>
    /// Müşteriden bugüne kadar yapılan toplam tahsilat tutarı
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal TotalPaid { get; set; } = 0m;

    /// <summary>
    /// Maksimum veresiye limiti (0 ise limitsiz)
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal CreditLimit { get; set; } = 5000m;

    [MaxLength(250)]
    public string? Note { get; set; }

    // Navigation Property
    public ICollection<Sale> Sales { get; set; } = new List<Sale>();
}

