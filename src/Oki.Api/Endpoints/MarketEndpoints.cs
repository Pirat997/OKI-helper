using Oki.Application;
using Oki.Application.Quotes;

namespace Oki.Api.Endpoints;

public static class MarketEndpoints
{
    public static void MapMarket(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/market/overview", (MarketService s, CancellationToken ct) => s.OverviewAsync(ct));

        app.MapGet("/api/market/history/{symbol}", async (string symbol, string? range, MarketService s, CancellationToken ct) =>
        {
            range ??= "1y";
            if (!HistoryRanges.IsValid(range)) return Results.BadRequest(new { error = "range must be 1m, 6m, 1y, 5y or max" });
            return (await s.HistoryAsync(symbol, range, ct)).ToHttp();
        });
    }
}
