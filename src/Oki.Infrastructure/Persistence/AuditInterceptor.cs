using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Oki.Application;
using Oki.Domain;

namespace Oki.Infrastructure.Persistence;

// Records who changed which domain entity and when. Only property names are stored for updates, never values,
// so encrypted/sensitive data can't leak into the log.
public class AuditInterceptor(ICurrentUser user, IClock clock) : SaveChangesInterceptor
{
    private record Pending(EntityEntry Entry, string Action, string? Key, string? Details);
    private readonly List<Pending> _pending = [];

    private static bool IsAudited(EntityEntry e) =>
        e.Metadata.ClrType.Namespace == typeof(AuditLog).Namespace && e.Entity is not AuditLog &&
        e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted;

    private static string? KeyOf(EntityEntry e) => e.Metadata.FindPrimaryKey()?.Properties
        .Select(p => e.Property(p.Name).CurrentValue?.ToString()).FirstOrDefault();

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData data, InterceptionResult<int> result, CancellationToken ct = default)
    {
        Collect(data.Context);
        return base.SavingChangesAsync(data, result, ct);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData data, InterceptionResult<int> result)
    {
        Collect(data.Context);
        return base.SavingChanges(data, result);
    }

    private void Collect(DbContext? ctx)
    {
        _pending.Clear();
        if (ctx is null) return;
        foreach (var e in ctx.ChangeTracker.Entries().Where(IsAudited))
        {
            var details = e.State == EntityState.Modified
                ? string.Join(",", e.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name))
                : null;
            _pending.Add(new Pending(e, e.State.ToString(), e.State == EntityState.Added ? null : KeyOf(e), details));
        }
    }

    // Audit rows are written after the save so generated keys of new entities are known.
    private bool AddLogs(DbContext? ctx)
    {
        if (ctx is null || _pending.Count == 0) return false;
        var items = _pending.ToList();
        _pending.Clear();
        foreach (var p in items)
            ctx.Set<AuditLog>().Add(new AuditLog
            {
                At = clock.UtcNow, UserId = user.UserIdOrNull, Action = p.Action,
                EntityType = p.Entry.Metadata.ClrType.Name, EntityId = p.Key ?? KeyOf(p.Entry), Details = p.Details,
            });
        return true;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData data, int result, CancellationToken ct = default)
    {
        if (AddLogs(data.Context)) await data.Context!.SaveChangesAsync(ct);
        return await base.SavedChangesAsync(data, result, ct);
    }

    public override int SavedChanges(SaveChangesCompletedEventData data, int result)
    {
        if (AddLogs(data.Context)) data.Context!.SaveChanges();
        return base.SavedChanges(data, result);
    }
}