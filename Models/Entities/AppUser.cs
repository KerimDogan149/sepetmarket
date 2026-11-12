using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace SepetMarket.Models.Entities;

public class AppUser : IdentityUser
{
    [Required]
    [MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    /// <summary>
    /// İleride Multi-Tenant yapısına geçildiğinde kullanıcının bağlı olduğu mağaza kimliği.
    /// </summary>
    public int StoreId { get; set; } = 1;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public bool IsActive { get; set; } = true;
}

