using System.ComponentModel.DataAnnotations;
using SepetMarket.Models.Entities;
using SepetMarket.Models.Enums;
using SepetMarket.Models.ViewModels;

namespace SepetMarket.Areas.Admin.Models;

public class AdminSupportTicketListItem
{
    public int Id { get; set; }
    public string TicketNo { get; set; } = string.Empty;
    public int CompanyId { get; set; }
    public string CompanyName { get; set; } = string.Empty;
    public string CompanyCode { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public SupportTicketCategory Category { get; set; }
    public SupportTicketPriority Priority { get; set; }
    public SupportTicketStatus Status { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime LastMessageAt { get; set; }
    public bool LastMessageByAdmin { get; set; }
    public int MessageCount { get; set; }
}

public class AdminSupportIndexViewModel
{
    public string? Search { get; set; }
    public int? CompanyIdFilter { get; set; }
    public string StatusFilter { get; set; } = "all";
    public string PriorityFilter { get; set; } = "all";
    public string CategoryFilter { get; set; } = "all";

    public int TotalCount { get; set; }
    public int WaitingReplyCount { get; set; }
    public int UrgentOrHighOpenCount { get; set; }
    public int ClosedCount { get; set; }

    public List<AdminCompanyDropdownItem> Companies { get; set; } = new();
    public PagedResult<AdminSupportTicketListItem> PagedTickets { get; set; } = new();
    public List<AdminSupportTicketListItem> Tickets => PagedTickets.Items;
}

public class AdminSupportDetailsViewModel
{
    public SupportTicket Ticket { get; set; } = null!;
    public Company Company { get; set; } = null!;
}

public class AdminReplyTicketViewModel
{
    [Required]
    public int TicketId { get; set; }

    [Required(ErrorMessage = "Yanıt mesajı boş olamaz.")]
    [MinLength(2, ErrorMessage = "Yanıt en az 2 karakter olmalıdır.")]
    [MaxLength(4000, ErrorMessage = "Yanıt en fazla 4000 karakter olabilir.")]
    public string Message { get; set; } = string.Empty;

    public bool CloseAfterReply { get; set; }
}
