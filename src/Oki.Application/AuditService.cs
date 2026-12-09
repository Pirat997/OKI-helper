using Microsoft.EntityFrameworkCore;

namespace Oki.Application;

public record AuditLogDto(int Id, DateTimeOffset At, string? UserId, string Action, string? EntityType, string? EntityId, string? Details);

public class AuditService(IAppDbContext db)
{
    public async Task<IReadOnlyList<AuditLogDto>> RecentAsync(int take)
    {
        take = Math.Clamp(take, 1, 500);
        var list = await db.AuditLogs.OrderByDescending(a => a.Id).Take(take).ToListAsync();
        return list.Select(a => new AuditLogDto(a.Id, a.At, a.UserId, a.Action, a.EntityType, a.EntityId, a.Details)).ToList();
    }
}
