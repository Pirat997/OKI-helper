using Oki.Application;
using Oki.Domain;

namespace Oki.Api.Endpoints;

public static class TransactionEndpoints
{
    public static void MapTransactions(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/accounts/{accountId:int}").RequireAuthorization();

        g.MapGet("/transactions", async (int accountId, int? page, int? pageSize, TransactionType? type,
                int? instrumentId, DateOnly? from, DateOnly? to, TransactionService s) =>
            (await s.ListAsync(accountId, page ?? 1, pageSize ?? 50, type, instrumentId, from, to)).ToHttp());
        g.MapPost("/transactions", async (int accountId, TransactionRequest r, TransactionService s) =>
            (await s.CreateAsync(accountId, r)).ToHttp(id =>
                Results.Created($"/api/accounts/{accountId}/transactions/{id}", new { Id = id })));
        g.MapPut("/transactions/{id:int}", async (int accountId, int id, TransactionRequest r, TransactionService s) =>
            (await s.UpdateAsync(accountId, id, r)).ToHttp());
        g.MapDelete("/transactions/{id:int}", async (int accountId, int id, TransactionService s) =>
            (await s.DeleteAsync(accountId, id)).ToNoContent());
        g.MapGet("/summary", async (int accountId, TransactionService s) => (await s.SummaryAsync(accountId)).ToHttp());
        g.MapGet("/valuation", async (int accountId, ValuationService s, CancellationToken ct) => (await s.AccountAsync(accountId, ct)).ToHttp());
    }
}
