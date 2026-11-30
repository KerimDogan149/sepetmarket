namespace SepetMarket.Models.Enums;

public enum SupportTicketCategory
{
    Technical = 1,
    Billing = 2,
    Account = 3,
    FeatureRequest = 4,
    Other = 5
}

public enum SupportTicketPriority
{
    Low = 1,
    Normal = 2,
    High = 3,
    Urgent = 4
}

public enum SupportTicketStatus
{
    Open = 1,
    InProgress = 2,
    Answered = 3,
    Closed = 4
}
