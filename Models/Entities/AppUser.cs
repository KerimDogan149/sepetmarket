using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace SepetMarket.Models.Entities;

public class AppUser : IdentityUser
{
    [Required]
    [MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    /// <summary>
    /// Kullanıcının bağlı olduğu mağaza (Company) kimliği.
    /// Sistem sahibi (SuperAdmin) kullanıcıları için null olabilir.
    /// </summary>
    public int? CompanyId { get; set; }

    public Company? Company { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public bool IsActive { get; set; } = true;
}

