using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SepetMarket.Models.Enums;

namespace SepetMarket.Models.Entities;

public class StockMovement : BaseEntity
{
    [Required]
    public int ProductId { get; set; }
    public Product? Product { get; set; }

    [Required]
    public StockMovementType MovementType { get; set; }

    /// <summary>
    /// İşlem gören miktar (+ veya - yönü MovementType ile belirlenir, burada pozitif ya da net değişim tutulur)
    /// </summary>
    public int Quantity { get; set; }

    public int PreviousStock { get; set; }

    public int NewStock { get; set; }

    /// <summary>
    /// İşlem anındaki birim alış maliyeti
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal UnitCost { get; set; }

    [MaxLength(250)]
    public string? Note { get; set; }

    public string? AppUserId { get; set; }
    public AppUser? AppUser { get; set; }
}

