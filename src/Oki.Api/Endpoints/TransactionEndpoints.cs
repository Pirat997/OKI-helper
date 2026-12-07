using Oki.Application;

namespace Oki.Api.Endpoints;

public static class TransactionEndpoints
{
    public static void MapTransactions(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/accounts/{accountId:int}").RequireAuthorization();

        g.MapGet("/transactions", async (int accountId, TransactionService s) => (await s.ListAsync(accountId)).ToHttp());
        g.MapPost("/transactions", async (int accountId, TransactionRequest r, TransactionService s) =>
            (await s.CreateAsync(accountId, r)).ToHttp(id =>
                Results.Created($"/api/accounts/{accountId}/transactions/{id}", new { Id = id })));
        g.MapDelete("/transactions/{id:int}", async (int accountId, int id, TransactionService s) =>
            (await s.DeleteAsync(accountId, id)).ToNoContent());
        g.MapGet("/summary", async (int accountId, TransactionService s) => (await s.SummaryAsync(accountId)).ToHttp());
    }
}
