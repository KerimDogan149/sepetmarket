using System.ComponentModel.DataAnnotations;

namespace SepetMarket.Models.Enums;

public enum StockMovementType
{
    [Display(Name = "Mal Alımı / Stok Girişi")]
    Purchase = 1,

    [Display(Name = "Satış Çıkışı")]
    Sale = 2,

    [Display(Name = "Müşteri İadesi (Stok Girişi)")]
    Return = 3,

    [Display(Name = "Zayi / Fire (Stok Çıkışı)")]
    Waste = 4,

    [Display(Name = "Sayım Düzeltme")]
    Adjustment = 5
}

