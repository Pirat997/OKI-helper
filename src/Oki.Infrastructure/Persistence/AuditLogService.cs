using Oki.Application;
using Oki.Domain;

namespace Oki.Infrastructure.Persistence;

public class AuditLogService(AppDbContext db, IClock clock) : IAuditLog
{
    public async Task LogAsync(string action, string? userId, string? details = null)
    {
        db.AuditLogs.Add(new AuditLog { At = clock.UtcNow, UserId = userId, Action = action, Details = details });
        await db.SaveChangesAsync();
    }
}
