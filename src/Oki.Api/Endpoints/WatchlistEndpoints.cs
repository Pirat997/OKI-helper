using Oki.Application;

namespace Oki.Api.Endpoints;

public static class WatchlistEndpoints
{
    public static void MapWatchlist(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/instruments/search", (WatchlistService s, string? q, CancellationToken ct) => s.SearchAsync(q, ct))
            .RequireAuthorization();
        app.MapPost("/api/instruments/import", async (ImportInstrumentRequest r, WatchlistService s, CancellationToken ct) =>
            (await s.ImportAsync(r, ct)).ToHttp()).RequireAuthorization();

        var g = app.MapGroup("/api/watchlist").RequireAuthorization();
        g.MapGet("/", (WatchlistService s, CancellationToken ct) => s.ListAsync(ct));
        g.MapPost("/{instrumentId:int}", async (int instrumentId, WatchlistService s, CancellationToken ct) =>
            (await s.AddAsync(instrumentId, ct)).ToNoContent());
        g.MapDelete("/{instrumentId:int}", async (int instrumentId, WatchlistService s, CancellationToken ct) =>
            (await s.RemoveAsync(instrumentId, ct)).ToNoContent());
    }
}
