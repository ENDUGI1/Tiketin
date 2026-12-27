using Microsoft.EntityFrameworkCore;
using Tiketin.Web.Contracts;
using Tiketin.Web.Data;
using Tiketin.Web.Services.Interfaces;

namespace Tiketin.Web.Services;

public class NotificationInbox(AppDbContext db, TimeProvider clock) : INotificationInbox
{
    public async Task<PagedResponse<NotificationResponse>> ListAsync(
        Guid userId, int page, int pageSize, CancellationToken ct = default)
    {
        var own = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        var total = await own.LongCountAsync(ct);
        var items = await own
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationResponse(
                n.Id, n.Type, n.TicketId, n.Ticket.TicketNumber, n.Ticket.Title, n.CreatedAt, n.ReadAt != null))
            .ToListAsync(ct);

        return new PagedResponse<NotificationResponse>(items, PageMeta.Create(page, pageSize, total));
    }

    public Task<int> CountUnreadAsync(Guid userId, CancellationToken ct = default)
        => db.Notifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, ct);

    public Task MarkAllReadAsync(Guid userId, CancellationToken ct = default)
        => MarkReadAsync(db.Notifications.Where(n => n.UserId == userId), ct);

    public Task MarkTicketReadAsync(Guid userId, Guid ticketId, CancellationToken ct = default)
        => MarkReadAsync(db.Notifications.Where(n => n.UserId == userId && n.TicketId == ticketId), ct);

    private Task MarkReadAsync(IQueryable<Domain.Notification> notifications, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return notifications
            .Where(n => n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
    }
}
