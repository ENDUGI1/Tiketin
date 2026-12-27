using Tiketin.Web.Contracts;
using Tiketin.Web.Domain;
using Tiketin.Web.Infrastructure;

namespace Tiketin.Web.Services.Interfaces;

public interface ITicketService
{
    /// <summary>Creates a ticket, generates its number, and records the Created event.</summary>
    Task<TicketDetailResponse> CreateAsync(UserContext actor, CreateTicketRequest request, CancellationToken ct = default);

    /// <summary>Lists tickets. Employees only ever see their own tickets.</summary>
    Task<PagedResponse<TicketListItem>> ListAsync(UserContext actor, TicketListQuery query, CancellationToken ct = default);

    /// <summary>Loads one ticket with comments and attachments. Internal notes are stripped for reporters.</summary>
    /// <exception cref="Domain.ForbiddenException">Employee requesting someone else's ticket.</exception>
    Task<TicketDetailResponse> GetAsync(UserContext actor, Guid ticketId, CancellationToken ct = default);

    /// <summary>Checks access without loading the ticket's content.</summary>
    /// <exception cref="Domain.ForbiddenException">Employee asking about someone else's ticket.</exception>
    Task EnsureCanViewAsync(UserContext actor, Guid ticketId, CancellationToken ct = default);

    /// <summary>Adds a comment. First non-internal staff comment stamps first_response_at.</summary>
    Task<CommentResponse> AddCommentAsync(UserContext actor, Guid ticketId, AddCommentRequest request, CancellationToken ct = default);

    /// <summary>Stores an uploaded file (5 MB max, images and PDF only) on the ticket.</summary>
    Task<AttachmentResponse> AddAttachmentAsync(
        UserContext actor, Guid ticketId, Stream content, string fileName, string contentType, long sizeBytes,
        Guid? commentId = null, CancellationToken ct = default);

    /// <summary>Opens an attachment for download, enforcing the same visibility rules as GetAsync.</summary>
    Task<(Stream Content, string FileName, string ContentType)> OpenAttachmentAsync(
        UserContext actor, Guid ticketId, Guid attachmentId, CancellationToken ct = default);

    /// <summary>Reporter rates a Resolved/Closed ticket, once.</summary>
    Task RateAsync(UserContext actor, Guid ticketId, RateTicketRequest request, CancellationToken ct = default);

    /// <summary>Audit trail, oldest first.</summary>
    Task<IReadOnlyList<TicketEventResponse>> GetEventsAsync(UserContext actor, Guid ticketId, CancellationToken ct = default);

    /// <summary>Staff-only status change; the transition must be legal. Resolving notifies the reporter.</summary>
    /// <exception cref="Domain.DomainRuleException">Illegal transition.</exception>
    /// <exception cref="Domain.ConflictException">Ticket changed since <paramref name="expectedVersion"/> was read.</exception>
    Task ChangeStatusAsync(UserContext actor, Guid ticketId, TicketStatus newStatus, uint? expectedVersion = null, CancellationToken ct = default);

    /// <summary>Assigns a technician. Admins may assign anyone; technicians only themselves.</summary>
    Task AssignAsync(UserContext actor, Guid ticketId, Guid? assigneeId, uint? expectedVersion = null, CancellationToken ct = default);

    /// <summary>Staff-only priority change, recorded in the audit trail.</summary>
    Task ChangePriorityAsync(UserContext actor, Guid ticketId, TicketPriority priority, uint? expectedVersion = null, CancellationToken ct = default);

    /// <summary>Reporter reopens a resolved ticket, allowed up to 7 days after resolution.</summary>
    Task ReopenAsync(UserContext actor, Guid ticketId, CancellationToken ct = default);
}
