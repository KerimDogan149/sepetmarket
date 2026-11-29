using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SepetMarket.Models.Entities;

public class SaleItem : BaseEntity
{
    [Required]
    public int SaleId { get; set; }
    public Sale? Sale { get; set; }

    [Required]
    public int ProductId { get; set; }
    public Product? Product { get; set; }

    /// <summary>
    /// Ürün adı ileride değişse bile eski fişlerde o anki adının korunması için snapshot alanı
    /// </summary>
    [Required]
    [MaxLength(150)]
    public string ProductName { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string Barcode { get; set; } = string.Empty;

    [Column(TypeName = "decimal(18,3)")]
    public decimal Quantity { get; set; }

    /// <summary>
    /// Satış anındaki birim alış maliyeti.
    /// Ürün alış fiyatı sonradan zam/indirim görse bile geçmiş satışların gerçek kârlılığını doğru hesaplamak için tutulur.
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal UnitCost { get; set; }

    /// <summary>
    /// Satış anındaki birim satış fiyatı
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal UnitPrice { get; set; }

    public int TaxRate { get; set; }

    /// <summary>
    /// Kalem toplam tutarı (Quantity * UnitPrice)
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal LineTotal { get; set; }
}

