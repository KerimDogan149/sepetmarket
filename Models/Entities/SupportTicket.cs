using System.ComponentModel.DataAnnotations;
using SepetMarket.Models.Enums;

namespace SepetMarket.Models.Entities;

public class SupportTicket : BaseEntity
{
    [Required, MaxLength(24)]
    public string TicketNo { get; set; } = string.Empty;

    [Required, MaxLength(180)]
    public string Subject { get; set; } = string.Empty;

    public SupportTicketCategory Category { get; set; } = SupportTicketCategory.Technical;

    public SupportTicketPriority Priority { get; set; } = SupportTicketPriority.Normal;

    public SupportTicketStatus Status { get; set; } = SupportTicketStatus.Open;

    [Required, MaxLength(64)]
    public string CreatedByUserId { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string CreatedByName { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string CreatedByEmail { get; set; } = string.Empty;

    public DateTime LastMessageAt { get; set; } = DateTime.Now;

    public bool LastMessageByAdmin { get; set; }

    public DateTime? ClosedAt { get; set; }

    [MaxLength(150)]
    public string? ClosedByName { get; set; }

    public ICollection<SupportTicketMessage> Messages { get; set; } = new List<SupportTicketMessage>();
}
