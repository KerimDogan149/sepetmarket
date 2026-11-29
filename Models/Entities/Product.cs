using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SepetMarket.Models.Entities;

public class Product : BaseEntity
{
    [Required(ErrorMessage = "Barkod numarası zorunludur.")]
    [RegularExpression(@"^\d{6,14}$", ErrorMessage = "Barkod numarası 6 ile 14 hane arasında ve yalnızca rakamlardan oluşmalıdır.")]
    [MaxLength(14, ErrorMessage = "Barkod en fazla 14 karakter olabilir.")]
    public string Barcode { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ürün adı zorunludur.")]
    [MaxLength(150, ErrorMessage = "Ürün adı en fazla 150 karakter olabilir.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Reyon / Kategori seçimi zorunludur.")]
    [Range(1, int.MaxValue, ErrorMessage = "Lütfen geçerli bir reyon/kategori seçiniz.")]
    public int CategoryId { get; set; }
    public Category? Category { get; set; }

    /// <summary>
    /// Birim Alış Maliyeti (Kâr-Zarar analizi için kritik)
    /// </summary>
    [Required(ErrorMessage = "Birim alış maliyeti zorunludur.")]
    [Range(0, 9999999.99, ErrorMessage = "Alış fiyatı 0 veya daha büyük olmalıdır.")]
    [Column(TypeName = "decimal(18,2)")]
    public decimal PurchasePrice { get; set; }

    /// <summary>
    /// KDV Dahil Perakende Satış Fiyatı
    /// </summary>
    [Required(ErrorMessage = "Perakende satış fiyatı zorunludur.")]
    [Range(0.01, 9999999.99, ErrorMessage = "Satış fiyatı 0'dan büyük olmalıdır.")]
    [Column(TypeName = "decimal(18,2)")]
    public decimal SalePrice { get; set; }

    /// <summary>
    /// KDV Oranı (Örn: 1, 10, 20)
    /// </summary>
    [Required(ErrorMessage = "KDV oranı seçimi zorunludur.")]
    [Range(0, 100, ErrorMessage = "KDV oranı %0 ile %100 arasında olmalıdır.")]
    public int TaxRate { get; set; } = 20;

    /// <summary>
    /// Mevcut Stok Miktarı (Tartılı ürünlerde gramaj hassasiyeti için decimal)
    /// </summary>
    [Required(ErrorMessage = "Açılış stok miktarı zorunludur.")]
    [Range(0, 9999999.999, ErrorMessage = "Stok miktarı 0 veya daha büyük olmalıdır.")]
    [Column(TypeName = "decimal(18,3)")]
    public decimal StockQuantity { get; set; }

    /// <summary>
    /// Kritik Stok Uyarı Eşiği (Stok bu değerin altına düşerse uyarı verir)
    /// </summary>
    [Required(ErrorMessage = "Kritik stok uyarı sınırı zorunludur.")]
    [Range(0.001, 999999.999, ErrorMessage = "Kritik stok eşiği 0'dan büyük olmalıdır.")]
    [Column(TypeName = "decimal(18,3)")]
    public decimal CriticalStockLevel { get; set; } = 5m;

    [Required(ErrorMessage = "Ürün birimi seçimi zorunludur.")]
    [MaxLength(20, ErrorMessage = "Birim en fazla 20 karakter olabilir.")]
    public string Unit { get; set; } = "Adet";

    /// <summary>
    /// Ürün dijital terazi ile tartılarak (kg/gramaj) satılabilir mi?
    /// </summary>
    [Display(Name = "Tartılabilir Ürün (Terazi)")]
    public bool IsWeighable { get; set; } = false;

    /// <summary>
    /// Kasa / POS ekranında üstteki hızlı butonlarda (Hızlı Okut) gösterilsin mi? (Favori / Hızlı Satış)
    /// </summary>
    [Display(Name = "Kasa Hızlı Butonlarında Göster")]
    public bool IsQuickSale { get; set; } = false;

    /// <summary>
    /// Kasa Hızlı Butonlarındaki gösterim sıralaması (0, 1, 2...)
    /// </summary>
    public int QuickSaleOrder { get; set; } = 0;

    // Navigation Properties
    public ICollection<StockMovement> StockMovements { get; set; } = new List<StockMovement>();
    public ICollection<SaleItem> SaleItems { get; set; } = new List<SaleItem>();
}

