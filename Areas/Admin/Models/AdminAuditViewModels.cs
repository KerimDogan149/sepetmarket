using SepetMarket.Models.Entities;
using SepetMarket.Models.ViewModels;
using SepetMarket.Services;

namespace SepetMarket.Areas.Admin.Models;

public class AdminAuditActorOption
{
    public string UserId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
}

public class AdminAuditLogsIndexViewModel
{
    public string? Search { get; set; }
    public string? ActorUserId { get; set; }
    public string Category { get; set; } = "all";
    public string Severity { get; set; } = "all";
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }

    public int TotalLogCount { get; set; }
    public int Last24HoursCount { get; set; }
    public int CriticalCount { get; set; }
    public int ImpersonationCount { get; set; }
    public int PartnerLast7DaysCount { get; set; }

    public AuditChainVerificationResult ChainStatus { get; set; } = new();
    public List<AdminAuditActorOption> Actors { get; set; } = new();
    public PagedResult<AdminAuditLog> PagedLogs { get; set; } = new();
    public List<AdminAuditLog> Logs => PagedLogs.Items;
}
