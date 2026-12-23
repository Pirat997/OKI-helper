using Oki.Application;
using Oki.Domain;

namespace Oki.Api.Endpoints;

public static class RetirementLimitsEndpoints
{
    public static void MapRetirementLimits(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/retirement").RequireAuthorization();
        group.MapGet("/tax-years", (RetirementLimitsService service, CancellationToken ct) => service.TaxYearsAsync(ct));
        group.MapGet("/contributions", (bool? selfEmployed, RetirementLimitsService service, CancellationToken ct) =>
            service.ContributionsAsync(selfEmployed ?? false, ct));
        app.MapPut("/api/admin/tax-years/{year:int}", async (int year, SaveTaxYearRequest request, RetirementLimitsService service, CancellationToken ct) =>
            (await service.SaveYearAsync(year, request, ct)).ToHttp()).RequireAuthorization(Roles.Admin);
    }
}
