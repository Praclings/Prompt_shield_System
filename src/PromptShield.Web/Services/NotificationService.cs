using Microsoft.EntityFrameworkCore;
using PromptShield.Web.Data;
using PromptShield.Web.Models;

namespace PromptShield.Web.Services;

public interface INotificationService
{
    Task NotifyAsync(string? userId, string title, string message, string? url = null, CancellationToken cancellationToken = default);
    Task<int> CountUnreadAsync(string userId, CancellationToken cancellationToken = default);
}

/// <summary>Writes in-app notifications (FSD PS-21).</summary>
public class NotificationService : INotificationService
{
    private readonly ApplicationDbContext _db;

    public NotificationService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task NotifyAsync(
        string? userId,
        string title,
        string message,
        string? url = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        _db.Notifications.Add(new Notification
        {
            UserId = userId,
            Title = Truncate(title, 200),
            Message = Truncate(message, 1000),
            Url = string.IsNullOrWhiteSpace(url) ? null : Truncate(url, 400),
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
    }

    public Task<int> CountUnreadAsync(string userId, CancellationToken cancellationToken = default) =>
        _db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead, cancellationToken);

    private static string Truncate(string value, int length) =>
        value.Length <= length ? value : value[..length];
}
