using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tiketin.Web.Contracts;
using Tiketin.Web.Infrastructure;
using Tiketin.Web.Services.Interfaces;

namespace Tiketin.Web.Pages;

public class NotificationsModel(INotificationInbox inbox) : PageModel
{
    public PagedResponse<NotificationResponse> Notifications { get; private set; } = null!;

    [BindProperty(SupportsGet = true)]
    public int P { get; set; } = 1;

    private Guid UserId => UserContext.FromPrincipal(User).UserId;

    public async Task OnGetAsync(CancellationToken ct)
        => Notifications = await inbox.ListAsync(UserId, Math.Max(1, P), 25, ct);

    public async Task<IActionResult> OnPostReadAllAsync(CancellationToken ct)
    {
        await inbox.MarkAllReadAsync(UserId, ct);
        return RedirectToPage();
    }
}
