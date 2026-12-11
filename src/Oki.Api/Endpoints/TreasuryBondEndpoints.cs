using Oki.Application;

namespace Oki.Api.Endpoints;

public static class TreasuryBondEndpoints
{
    public static void MapTreasuryBonds(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/treasury-bonds").RequireAuthorization();
        group.MapPost("/calculate", async (BondCalculationRequest r, TreasuryBondService s) => (await s.CalculateAsync(r)).ToHttp());
        var holdings = group.MapGroup("/holdings");
        holdings.MapGet("/", (DateOnly? asOf, TreasuryBondService s) => s.ListAsync(asOf));
        holdings.MapGet("/{id:int}", async (int id, DateOnly? asOf, TreasuryBondService s) => (await s.GetAsync(id, asOf)).ToHttp());
        holdings.MapPost("/", async (BondHoldingRequest r, TreasuryBondService s) =>
            (await s.SaveAsync(null, r)).ToHttp(h => Results.Created($"/api/treasury-bonds/holdings/{h.Id}", h)));
        holdings.MapPut("/{id:int}", async (int id, BondHoldingRequest r, TreasuryBondService s) => (await s.SaveAsync(id, r)).ToHttp());
        holdings.MapDelete("/{id:int}", async (int id, TreasuryBondService s) => (await s.DeleteAsync(id)).ToNoContent());
    }
}
