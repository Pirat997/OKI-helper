using Oki.Application;
using Oki.Domain;

namespace Oki.Api.Endpoints;

public static class AdminEndpoints
{
    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/admin").RequireAuthorization(Roles.Admin);
        g.MapGet("/audit-log", (AuditService s, int? take) => s.RecentAsync(take ?? 100));
    }
}
