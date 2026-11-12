using System.ComponentModel.DataAnnotations;

namespace SepetMarket.Models.Entities;

/// <summary>
/// Tüm tabloların miras aldığı temel sınıf.
/// İleride Multi-Tenant (Çoklu Mağaza) yapısına geçildiğinde StoreId alanı üzerinden
/// EF Core Global Query Filter uygulanarak veriler mağaza bazlı izole edilecektir.
/// </summary>
public abstract class BaseEntity
{
    [Key]
    public int Id { get; set; }

    /// <summary>
    /// Tek mağaza (Single-Tenant) aşamasında varsayılan olarak 1 atanır.
    /// </summary>
    public int StoreId { get; set; } = 1;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime? UpdatedAt { get; set; }

    public bool IsActive { get; set; } = true;
}

