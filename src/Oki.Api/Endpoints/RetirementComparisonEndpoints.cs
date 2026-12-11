using Oki.Application;

namespace Oki.Api.Endpoints;

public static class RetirementComparisonEndpoints
{
    public static void MapRetirementComparison(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/public/retirement-compare", async (RetirementCompareRequest request,
            RetirementComparisonService service, CancellationToken ct) =>
            (await service.CompareAsync(request, ct)).ToHttp())
            .AllowAnonymous().RequireRateLimiting("public");
}
