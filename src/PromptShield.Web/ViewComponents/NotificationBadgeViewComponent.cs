using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using PromptShield.Web.Models;
using PromptShield.Web.Services;

namespace PromptShield.Web.ViewComponents;

public class NotificationBadgeViewComponent : ViewComponent
{
    private readonly INotificationService _notifications;
    private readonly UserManager<ApplicationUser> _users;

    public NotificationBadgeViewComponent(
        INotificationService notifications,
        UserManager<ApplicationUser> users)
    {
        _notifications = notifications;
        _users = users;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = _users.GetUserId(UserClaimsPrincipal);
        if (string.IsNullOrEmpty(userId))
        {
            return Content(string.Empty);
        }

        var count = await _notifications.CountUnreadAsync(userId);
        return View(count);
    }
}
