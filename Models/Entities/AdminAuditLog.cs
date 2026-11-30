using System.ComponentModel.DataAnnotations;

namespace SepetMarket.Models.Entities;

/// <summary>
/// Platform yöneticilerinin (SuperAdmin / SystemOwner) yaptığı tüm kritik işlemlerin
/// değiştirilemez (append-only) ve SHA-256 zincir imzalı denetim kaydı.
/// </summary>
public class AdminAuditLog
{
    public long Id { get; set; }

    public DateTime CreatedAt { get; set; }

    [Required, MaxLength(64)]
    public string ActorUserId { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string ActorName { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string ActorEmail { get; set; } = string.Empty;

    [Required, MaxLength(40)]
    public string ActorRole { get; set; } = string.Empty;

    /// <summary>
    /// Auth, Company, Subscription, User, Impersonation
    /// </summary>
    [Required, MaxLength(40)]
    public string Category { get; set; } = string.Empty;

    /// <summary>
    /// CompanyCreated, SubscriptionChanged, PasswordReset, ImpersonationStarted vb.
    /// </summary>
    [Required, MaxLength(60)]
    public string Action { get; set; } = string.Empty;

    /// <summary>
    /// Info, Warning, Critical
    /// </summary>
    [Required, MaxLength(20)]
    public string Severity { get; set; } = "Info";

    public int? TargetCompanyId { get; set; }

    [MaxLength(150)]
    public string? TargetCompanyName { get; set; }

    [MaxLength(64)]
    public string? TargetEntityId { get; set; }

    [Required, MaxLength(400)]
    public string Summary { get; set; } = string.Empty;

    public string? OldValuesJson { get; set; }

    public string? NewValuesJson { get; set; }

    [MaxLength(64)]
    public string? IpAddress { get; set; }

    [MaxLength(256)]
    public string? UserAgent { get; set; }

    [Required, MaxLength(64)]
    public string PreviousHash { get; set; } = string.Empty;

    [Required, MaxLength(64)]
    public string RowHash { get; set; } = string.Empty;
}
