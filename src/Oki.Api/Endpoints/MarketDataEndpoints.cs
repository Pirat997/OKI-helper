using Oki.Application;

namespace Oki.Api.Endpoints;

public static class MarketDataEndpoints
{
    public static void MapMarketData(this IEndpointRouteBuilder app)
    {
        var privateGroup = app.MapGroup("/api").RequireAuthorization();
        privateGroup.MapPost("/market/refresh", (MarketDataService s, CancellationToken ct) => s.RefreshForCurrentUserAsync(ct));
        privateGroup.MapGet("/accounts/{id:int}/snapshots", async (int id, int? days, MarketDataService s, CancellationToken ct) =>
            (await s.SnapshotsAsync(id, days ?? 365, ct)).ToHttp());
    }
}
