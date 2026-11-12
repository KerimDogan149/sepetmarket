using System.ComponentModel.DataAnnotations;

namespace SepetMarket.Models.Entities;

public class Category : BaseEntity
{
    [Required(ErrorMessage = "Kategori adı zorunludur.")]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(250)]
    public string? Description { get; set; }

    // Navigation Property
    public ICollection<Product> Products { get; set; } = new List<Product>();
}

