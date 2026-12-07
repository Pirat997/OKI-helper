using Oki.Application;
using Oki.Domain;

namespace Oki.Api.Endpoints;

public static class InstrumentEndpoints
{
    public static void MapInstruments(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/instruments").RequireAuthorization();

        g.MapGet("/", (InstrumentService s, string? q, InstrumentType? type) => s.ListAsync(q, type));
        g.MapPost("/", async (InstrumentRequest r, InstrumentService s) =>
            (await s.CreateAsync(r)).ToHttp(i => Results.Created($"/api/instruments/{i.Id}", i)));
        g.MapPut("/{id:int}", async (int id, InstrumentRequest r, InstrumentService s) => (await s.UpdateAsync(id, r)).ToHttp());
        g.MapDelete("/{id:int}", async (int id, InstrumentService s) => (await s.DeleteAsync(id)).ToNoContent());
    }
}
