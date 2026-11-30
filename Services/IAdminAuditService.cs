namespace SepetMarket.Services;

public static class AuditCategories
{
    public const string Auth = "Auth";
    public const string Company = "Company";
    public const string Subscription = "Subscription";
    public const string User = "User";
    public const string Impersonation = "Impersonation";
    public const string Support = "Support";
}

public static class AuditSeverities
{
    public const string Info = "Info";
    public const string Warning = "Warning";
    public const string Critical = "Critical";
}

public sealed class AdminAuditEntry
{
    public string Category { get; set; } = AuditCategories.Company;
    public string Action { get; set; } = string.Empty;
    public string Severity { get; set; } = AuditSeverities.Info;
    public string Summary { get; set; } = string.Empty;

    public int? TargetCompanyId { get; set; }
    public string? TargetCompanyName { get; set; }
    public string? TargetEntityId { get; set; }

    public object? OldValues { get; set; }
    public object? NewValues { get; set; }

    // Opsiyonel: Login/Logout gibi User.Identity'nin henüz oluşmadığı durumlarda açıkça verilebilir
    public string? ActorUserId { get; set; }
    public string? ActorName { get; set; }
    public string? ActorEmail { get; set; }
    public string? ActorRole { get; set; }
}

public sealed class AuditChainVerificationResult
{
    public bool IsValid { get; set; } = true;
    public int CheckedCount { get; set; }
    public long? FirstBrokenLogId { get; set; }
    public string? FailureReason { get; set; }
}

public interface IAdminAuditService
{
    Task LogAsync(AdminAuditEntry entry);
    Task<AuditChainVerificationResult> VerifyChainIntegrityAsync();
}
