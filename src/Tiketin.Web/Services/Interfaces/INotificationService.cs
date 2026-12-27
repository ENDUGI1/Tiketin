using Tiketin.Web.Domain;

namespace Tiketin.Web.Services.Interfaces;

/// <summary>
/// Ticket lifecycle notifications: in the app, and by email for assignment and
/// resolution. Nobody is notified of their own action. Implementations must never
/// throw: a failed notification must not fail the business operation.
/// </summary>
public interface INotificationService
{
    Task TicketAssignedAsync(Ticket ticket, AppUser assignee, Guid actorId, CancellationToken ct = default);

    Task TicketResolvedAsync(Ticket ticket, AppUser reporter, Guid actorId, CancellationToken ct = default);

    /// <summary>Tells the reporter and the technician; internal notes reach the technician only.</summary>
    Task TicketCommentedAsync(Ticket ticket, bool isInternal, Guid actorId, CancellationToken ct = default);

    Task TicketReopenedAsync(Ticket ticket, Guid actorId, CancellationToken ct = default);
}
