using Oki.Application;

namespace Oki.Api.Endpoints;

public static class GemEndpoints
{
    public static void MapGem(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/gem").RequireAuthorization();
        group.MapGet("/config", async (GemService s, CancellationToken ct) => (await s.GetConfigAsync(ct)).ToHttp());
        group.MapPut("/config", async (GemConfigRequest r, GemService s, CancellationToken ct) => (await s.SaveConfigAsync(r, ct)).ToHttp());
        group.MapGet("/status", async (GemService s, CancellationToken ct) => (await s.StatusAsync(ct)).ToHttp());
        group.MapGet("/history", async (int? take, GemService s, CancellationToken ct) => (await s.HistoryAsync(take ?? 60, ct)).ToHttp());
        group.MapPost("/backtest", async (GemBacktestRequest r, GemService s, CancellationToken ct) => (await s.BacktestAsync(r, ct)).ToHttp());
    }
}
