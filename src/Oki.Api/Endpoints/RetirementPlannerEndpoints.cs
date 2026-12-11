using Oki.Application;
using Oki.Domain;

namespace Oki.Api.Endpoints;

public static class RetirementPlannerEndpoints
{
    public static void MapRetirementPlanners(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/retirement").RequireAuthorization();
        group.MapPost("/planners/{wrapper}/project", async (string wrapper, ProjectionInput input,
            RetirementPlannerService service, CancellationToken ct) =>
            (await service.ProjectAsync(wrapper, input, ct)).ToHttp(p => Results.Created($"/api/retirement/runs/{p.Id}", p)));
        group.MapGet("/runs", (RetirementPlannerService service, CancellationToken ct) => service.ListAsync(ct));
        group.MapGet("/runs/{id:int}", async (int id, RetirementPlannerService service, CancellationToken ct) =>
            (await service.GetAsync(id, ct)).ToHttp());
    }
}
