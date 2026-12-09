using Oki.Application;

namespace Oki.Api.Endpoints;

public static class ProfileEndpoints
{
    public static void MapProfile(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/profile").RequireAuthorization();
        g.MapGet("/", (ProfileService s) => s.GetAsync());
        g.MapPut("/", async (ProfileRequest r, ProfileService s) => (await s.UpdateAsync(r)).ToHttp());
    }
}
