using Oki.Application;

namespace Oki.Api.Endpoints;

public static class IkeIkzeComparisonEndpoints
{
    public static void MapIkeIkzeComparison(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/public").AllowAnonymous().RequireRateLimiting("public");
        group.MapPost("/ike-ikze-compare", async (IkeIkzeCompareRequest request,
            IkeIkzeComparisonService service, CancellationToken ct) =>
            (await service.CompareAsync(request, ct)).ToHttp());
        group.MapGet("/tax-years/{year:int}", async (int year, IkeIkzeComparisonService service,
            CancellationToken ct) => (await service.TaxYearAsync(year, ct)).ToHttp());
    }
}
