namespace Tiketin.Web.Services.Interfaces;

/// <summary>
/// Tells open pages that something changed. Messages carry ids only; pages re-read the
/// data through the normal, access-checked routes. Implementations must never throw.
/// </summary>
public interface IRealtimePublisher
{
    /// <summary>A ticket changed: refreshes staff queues and pages showing that ticket.</summary>
    /// <param name="ticketId">The changed ticket.</param>
    /// <param name="staffOnly">True for internal notes, whose existence reporters must not learn of.</param>
    Task TicketChangedAsync(Guid ticketId, bool staffOnly = false);

    /// <summary>Several tickets changed at once (background jobs): refreshes staff queues.</summary>
    Task QueueChangedAsync();

    /// <summary>A user received a notification.</summary>
    Task NotificationAddedAsync(Guid userId, string message, string url);
}
