using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Tiketin.Web.Contracts;
using Tiketin.Web.Infrastructure;
using Tiketin.Web.Services.Interfaces;

namespace Tiketin.Web.Controllers.Api;

/// <summary>The caller's own in-app notifications.</summary>
[ApiController]
[Route("api/v1/notifications")]
[Produces("application/json")]
public class NotificationsController(INotificationInbox inbox) : ControllerBase
{
    private Guid UserId => UserContext.FromPrincipal(User).UserId;

    /// <summary>Lists notifications, newest first.</summary>
    /// <response code="200">Paginated notifications.</response>
    /// <response code="401">Not authenticated.</response>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResponse<NotificationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PagedResponse<NotificationResponse>>> List(
        [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 20, CancellationToken ct = default)
        => Ok(await inbox.ListAsync(UserId, page, pageSize, ct));

    /// <summary>Number of unread notifications.</summary>
    /// <response code="200">Unread count.</response>
    /// <response code="401">Not authenticated.</response>
    [HttpGet("unread-count")]
    [ProducesResponseType(typeof(ApiResponse<UnreadCountResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<UnreadCountResponse>>> UnreadCount(CancellationToken ct)
        => Ok(new ApiResponse<UnreadCountResponse>(new UnreadCountResponse(await inbox.CountUnreadAsync(UserId, ct))));

    /// <summary>Marks every notification as read.</summary>
    /// <response code="204">Done.</response>
    /// <response code="401">Not authenticated.</response>
    [HttpPost("read-all")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        await inbox.MarkAllReadAsync(UserId, ct);
        return NoContent();
    }
}
