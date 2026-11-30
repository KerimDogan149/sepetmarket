using System.ComponentModel.DataAnnotations;

namespace SepetMarket.Models.Entities;

/// <summary>
/// Tüm mağaza tablolarının miras aldığı temel sınıf.
/// Multi-Tenant (Çoklu Mağaza) yapısında CompanyId alanı üzerinden
/// EF Core Global Query Filter uygulanarak veriler mağaza bazlı izole edilir.
/// </summary>
public abstract class BaseEntity
{
    [Key]
    public int Id { get; set; }

    /// <summary>
    /// Kaydın ait olduğu mağaza (Company) kimliği.
    /// </summary>
    public int CompanyId { get; set; } = 1;

    public Company? Company { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime? UpdatedAt { get; set; }

    public bool IsActive { get; set; } = true;
}

