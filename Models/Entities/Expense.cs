using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SepetMarket.Models.Enums;

namespace SepetMarket.Models.Entities;

public class Expense : BaseEntity
{
    [Required(ErrorMessage = "Gider başlığı zorunludur.")]
    [MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [Required]
    public ExpenseCategory Category { get; set; } = ExpenseCategory.Other;

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    public DateTime ExpenseDate { get; set; } = DateTime.Now;

    [MaxLength(500)]
    public string? Description { get; set; }

    public string? AppUserId { get; set; }
    public AppUser? AppUser { get; set; }
}

