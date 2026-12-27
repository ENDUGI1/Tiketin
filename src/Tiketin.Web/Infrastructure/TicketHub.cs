using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Tiketin.Web.Domain;
using Tiketin.Web.Services.Interfaces;

namespace Tiketin.Web.Infrastructure;

/// <summary>Live updates for signed-in pages. See <see cref="IRealtimePublisher"/>.</summary>
[Authorize]
public class TicketHub(ITicketService ticketService) : Hub
{
    public const string Path = "/hubs/tickets";
    public const string StaffGroup = "staff";

    public static string UserGroup(Guid userId) => $"user:{userId}";
    public static string ReporterGroup(Guid ticketId) => $"ticket:{ticketId}";

    public override async Task OnConnectedAsync()
    {
        var actor = UserContext.FromPrincipal(Context.User!);
        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(actor.UserId));
        if (actor.IsStaff)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, StaffGroup);
        }

        await base.OnConnectedAsync();
    }

    /// <summary>Follows one ticket. Staff already receive every change.</summary>
    public async Task WatchTicket(Guid ticketId)
    {
        var actor = UserContext.FromPrincipal(Context.User!);
        if (actor.IsStaff)
        {
            return;
        }

        try
        {
            await ticketService.EnsureCanViewAsync(actor, ticketId, Context.ConnectionAborted);
        }
        catch (Exception ex) when (ex is NotFoundException or ForbiddenException)
        {
            throw new HubException(ex.Message);
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, ReporterGroup(ticketId));
    }
}

public class SignalRPublisher(IHubContext<TicketHub> hub, ILogger<SignalRPublisher> logger) : IRealtimePublisher
{
    public Task TicketChangedAsync(Guid ticketId, bool staffOnly = false)
        => SendAsync(
            staffOnly
                ? hub.Clients.Group(TicketHub.StaffGroup)
                : hub.Clients.Groups(TicketHub.StaffGroup, TicketHub.ReporterGroup(ticketId)),
            "ticketChanged", ticketId);

    public Task QueueChangedAsync()
        => SendAsync(hub.Clients.Group(TicketHub.StaffGroup), "queueChanged");

    public Task NotificationAddedAsync(Guid userId, string message, string url)
        => SendAsync(hub.Clients.Group(TicketHub.UserGroup(userId)), "notificationAdded", message, url);

    private async Task SendAsync(IClientProxy clients, string method, params object?[] args)
    {
        try
        {
            await clients.SendCoreAsync(method, args);
        }
        catch (Exception ex)
        {
            // A missed live update must never fail the ticket operation.
            logger.LogWarning(ex, "Failed to publish {Method}", method);
        }
    }
}
