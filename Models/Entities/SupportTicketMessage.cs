using System.ComponentModel.DataAnnotations;

namespace SepetMarket.Models.Entities;

public class SupportTicketMessage : BaseEntity
{
    public int TicketId { get; set; }
    public SupportTicket? Ticket { get; set; }

    [Required, MaxLength(64)]
    public string SenderUserId { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string SenderName { get; set; } = string.Empty;

    [Required, MaxLength(40)]
    public string SenderRole { get; set; } = string.Empty;

    public bool IsFromAdmin { get; set; }

    [Required, MaxLength(4000)]
    public string Message { get; set; } = string.Empty;
}
