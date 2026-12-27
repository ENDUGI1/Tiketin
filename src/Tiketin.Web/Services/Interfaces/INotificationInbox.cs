using Tiketin.Web.Contracts;

namespace Tiketin.Web.Services.Interfaces;

/// <summary>A user's own in-app notifications.</summary>
public interface INotificationInbox
{
    /// <summary>Newest first.</summary>
    Task<PagedResponse<NotificationResponse>> ListAsync(Guid userId, int page, int pageSize, CancellationToken ct = default);

    Task<int> CountUnreadAsync(Guid userId, CancellationToken ct = default);

    Task MarkAllReadAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Opening a ticket counts as reading what was said about it.</summary>
    Task MarkTicketReadAsync(Guid userId, Guid ticketId, CancellationToken ct = default);
}
