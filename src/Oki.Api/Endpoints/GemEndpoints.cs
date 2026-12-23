using Oki.Application;

namespace Oki.Api.Endpoints;

public static class GemEndpoints
{
    public static void MapGem(this IEndpointRouteBuilder app)
    {
        var publicGem = app.MapGroup("/api/public/gem").AllowAnonymous().RequireRateLimiting("public");
        publicGem.MapGet("/instruments", async (string? q, WatchlistService s, CancellationToken ct) =>
        {
            if (q is { Length: > 64 })
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["q"] = ["Search text is limited to 64 characters."] });
            return Results.Ok(await s.SearchPublicAsync(q, ct));
        });
        publicGem.MapPost("/signal", async (PublicGemConfig config, PublicGemService s, CancellationToken ct) =>
            (await s.SignalAsync(config, ct)).ToHttp());
        publicGem.MapPost("/backtest", async (PublicGemBacktestRequest request, PublicGemService s, CancellationToken ct) =>
            (await s.BacktestAsync(request, ct)).ToHttp());

        var group = app.MapGroup("/api/gem").RequireAuthorization();
        group.MapGet("/config", async (GemService s, CancellationToken ct) => (await s.GetConfigAsync(ct)).ToHttp());
        group.MapPut("/config", async (GemConfigRequest r, GemService s, CancellationToken ct) => (await s.SaveConfigAsync(r, ct)).ToHttp());
        group.MapGet("/status", async (GemService s, CancellationToken ct) => (await s.StatusAsync(ct)).ToHttp());
        group.MapGet("/history", async (int? take, GemService s, CancellationToken ct) => (await s.HistoryAsync(take ?? 60, ct)).ToHttp());
        group.MapPost("/backtest", async (GemBacktestRequest r, GemService s, CancellationToken ct) => (await s.BacktestAsync(r, ct)).ToHttp());
    }
}
