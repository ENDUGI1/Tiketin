using Tiketin.Web.Domain;

namespace Tiketin.Web.Contracts;

public record NotificationResponse(
    long Id,
    NotificationType Type,
    Guid TicketId,
    string TicketNumber,
    string TicketTitle,
    DateTimeOffset CreatedAt,
    bool IsRead);

public record UnreadCountResponse(int Count);
