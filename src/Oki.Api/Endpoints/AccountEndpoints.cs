using Oki.Application;

namespace Oki.Api.Endpoints;

public static class AccountEndpoints
{
    public static void MapAccounts(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/accounts").RequireAuthorization();

        g.MapGet("/", (AccountService s) => s.ListAsync());
        g.MapGet("/{id:int}", async (int id, AccountService s) => (await s.GetAsync(id)).ToHttp());
        g.MapPost("/", async (AccountRequest r, AccountService s) =>
            (await s.CreateAsync(r)).ToHttp(a => Results.Created($"/api/accounts/{a.Id}", a)));
        g.MapPut("/{id:int}", async (int id, AccountRequest r, AccountService s) => (await s.UpdateAsync(id, r)).ToHttp());
        g.MapDelete("/{id:int}", async (int id, AccountService s) => (await s.DeleteAsync(id)).ToNoContent());
    }
}
