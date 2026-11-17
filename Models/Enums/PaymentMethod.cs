using System.ComponentModel.DataAnnotations;

namespace SepetMarket.Models.Enums;

public enum PaymentMethod
{
    [Display(Name = "Nakit")]
    Cash = 1,

    [Display(Name = "Kredi Kartı")]
    CreditCard = 2,

    [Display(Name = "Parçalı Ödeme (Nakit + Kart)")]
    Split = 3,

    [Display(Name = "Yemek Kartı")]
    MealCard = 4,

    [Display(Name = "Cari / Açık Hesap")]
    CreditAccount = 5
}

