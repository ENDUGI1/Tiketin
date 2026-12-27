namespace Tiketin.Web.Domain;

/// <summary>One in-app message to one user about one ticket.</summary>
public class Notification
{
    public long Id { get; set; }

    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public Guid TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;

    public NotificationType Type { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}

public enum NotificationType : short
{
    Assigned = 1,
    Resolved = 2,
    Commented = 3,
    Reopened = 4
}
