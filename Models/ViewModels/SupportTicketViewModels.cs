using System.ComponentModel.DataAnnotations;
using SepetMarket.Models.Entities;
using SepetMarket.Models.Enums;

namespace SepetMarket.Models.ViewModels;

public class StoreSupportIndexViewModel
{
    public string CompanyName { get; set; } = string.Empty;
    public string? Search { get; set; }
    public string StatusFilter { get; set; } = "all";
    public string CategoryFilter { get; set; } = "all";

    public int TotalCount { get; set; }
    public int OpenOrInProgressCount { get; set; }
    public int AnsweredCount { get; set; }
    public int ClosedCount { get; set; }

    public PagedResult<SupportTicket> PagedTickets { get; set; } = new();
    public List<SupportTicket> Tickets => PagedTickets.Items;
}

public class CreateSupportTicketViewModel
{
    [Required(ErrorMessage = "Talep başlığı zorunludur.")]
    [MinLength(4, ErrorMessage = "Talep başlığı en az 4 karakter olmalıdır.")]
    [MaxLength(180, ErrorMessage = "Talep başlığı en fazla 180 karakter olabilir.")]
    public string Subject { get; set; } = string.Empty;

    public SupportTicketCategory Category { get; set; } = SupportTicketCategory.Technical;

    public SupportTicketPriority Priority { get; set; } = SupportTicketPriority.Normal;

    [Required(ErrorMessage = "Açıklama mesajı zorunludur.")]
    [MinLength(10, ErrorMessage = "Lütfen sorununuzu en az 10 karakter ile açıklayınız.")]
    [MaxLength(4000, ErrorMessage = "Mesaj en fazla 4000 karakter olabilir.")]
    public string Message { get; set; } = string.Empty;
}

public class ReplySupportTicketViewModel
{
    [Required]
    public int TicketId { get; set; }

    [Required(ErrorMessage = "Yanıt mesajı boş olamaz.")]
    [MinLength(2, ErrorMessage = "Lütfen en az 2 karakterlik bir yanıt yazınız.")]
    [MaxLength(4000, ErrorMessage = "Mesaj en fazla 4000 karakter olabilir.")]
    public string Message { get; set; } = string.Empty;
}

public static class SupportTicketDisplayHelper
{
    public static string CategoryLabel(SupportTicketCategory category) => category switch
    {
        SupportTicketCategory.Technical => "Teknik Sorun",
        SupportTicketCategory.Billing => "Abonelik & Süre",
        SupportTicketCategory.Account => "Hesap & Yetki",
        SupportTicketCategory.FeatureRequest => "Öneri / Talep",
        _ => "Diğer"
    };

    public static string PriorityLabel(SupportTicketPriority priority) => priority switch
    {
        SupportTicketPriority.Low => "Düşük",
        SupportTicketPriority.Normal => "Normal",
        SupportTicketPriority.High => "Yüksek",
        SupportTicketPriority.Urgent => "Acil",
        _ => "Normal"
    };

    public static string StatusLabel(SupportTicketStatus status) => status switch
    {
        SupportTicketStatus.Open => "Yanıt Bekliyor",
        SupportTicketStatus.InProgress => "İnceleniyor",
        SupportTicketStatus.Answered => "Yanıtlandı",
        SupportTicketStatus.Closed => "Çözüldü",
        _ => "Açık"
    };
}
