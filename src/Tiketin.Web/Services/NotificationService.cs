using Tiketin.Web.Data;
using Tiketin.Web.Domain;
using Tiketin.Web.Infrastructure;
using Tiketin.Web.Services.Interfaces;

namespace Tiketin.Web.Services;

public class NotificationService(
    IServiceScopeFactory scopeFactory,
    IRealtimePublisher realtime,
    EmailNotifier email,
    TimeProvider clock,
    ILogger<NotificationService> logger) : INotificationService
{
    public async Task TicketAssignedAsync(
        Ticket ticket, AppUser assignee, Guid actorId, CancellationToken ct = default)
    {
        if (assignee.Id == actorId)
        {
            return;
        }

        await NotifyAsync(ticket, NotificationType.Assigned, assignee.Id);
        await email.TicketAssignedAsync(ticket, assignee, ct);
    }

    public async Task TicketResolvedAsync(
        Ticket ticket, AppUser reporter, Guid actorId, CancellationToken ct = default)
    {
        if (reporter.Id == actorId)
        {
            return;
        }

        await NotifyAsync(ticket, NotificationType.Resolved, reporter.Id);
        await email.TicketResolvedAsync(ticket, reporter, ct);
    }

    public async Task TicketCommentedAsync(
        Ticket ticket, bool isInternal, Guid actorId, CancellationToken ct = default)
    {
        Guid?[] recipients = isInternal ? [ticket.AssigneeId] : [ticket.ReporterId, ticket.AssigneeId];
        foreach (var userId in recipients.OfType<Guid>().Distinct().Where(id => id != actorId))
        {
            await NotifyAsync(ticket, NotificationType.Commented, userId);
        }
    }

    public async Task TicketReopenedAsync(Ticket ticket, Guid actorId, CancellationToken ct = default)
    {
        if (ticket.AssigneeId is { } assigneeId && assigneeId != actorId)
        {
            await NotifyAsync(ticket, NotificationType.Reopened, assigneeId);
        }
    }

    private async Task NotifyAsync(Ticket ticket, NotificationType type, Guid userId)
    {
        try
        {
            // Own scope: a failure here cannot leave the caller's DbContext dirty. The
            // ticket change is already saved, so an aborted request must not cancel this.
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Notifications.Add(new Notification
            {
                UserId = userId,
                TicketId = ticket.Id,
                Type = type,
                CreatedAt = clock.GetUtcNow()
            });
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to store {Type} notification for ticket {Ticket}", type, ticket.TicketNumber);
            return;
        }

        await realtime.NotificationAddedAsync(
            userId, $"{UiText.NotificationLabel(type)}: {ticket.Title}", $"/tickets/{ticket.Id}");
    }
}
