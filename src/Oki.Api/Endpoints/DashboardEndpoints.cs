using Oki.Application;

namespace Oki.Api.Endpoints;

public static class DashboardEndpoints
{
    public static void MapDashboard(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dashboard", (ValuationService s, CancellationToken ct) => s.DashboardAsync(ct)).RequireAuthorization();
    }
}
