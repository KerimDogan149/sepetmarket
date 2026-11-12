using System.ComponentModel.DataAnnotations;

namespace SepetMarket.Models.Enums;

public enum ExpenseCategory
{
    [Display(Name = "Toptancı / Mal Ödemesi")]
    SupplierPayment = 1,

    [Display(Name = "Kira Gideri")]
    Rent = 2,

    [Display(Name = "Fatura (Elektrik, Su, İnternet vb.)")]
    Utility = 3,

    [Display(Name = "Personel Gideri")]
    Salary = 4,

    [Display(Name = "Diğer Mağaza Gideri")]
    Other = 5
}

