using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Oki.Api.Data;
using Oki.Api.Domain;
using Oki.Api.Portfolio;

namespace Oki.Api.Endpoints;

public record TransactionRequest(TransactionType Type, DateOnly Date, int? InstrumentId, decimal? Quantity, decimal? Price, decimal? Commission, decimal? Amount, string? Note);
public record TransactionDto(int Id, TransactionType Type, DateOnly Date, int? InstrumentId, string? Symbol, decimal? Quantity, decimal? Price, decimal Commission, decimal Amount, string? Note);
public record PositionDto(int InstrumentId, string Symbol, string Name, string Currency, decimal Quantity, decimal AverageCost, decimal CostBasis);
public record SummaryDto(decimal Cash, decimal TotalDeposits, decimal TotalWithdrawals, decimal Dividends, decimal Fees, decimal RealizedPnl, IReadOnlyList<PositionDto> Positions);

public static class TransactionEndpoints
{
    private static bool IsTrade(TransactionType t) => t is TransactionType.Buy or TransactionType.Sell;

    private static Dictionary<string, string[]>? Validate(TransactionRequest r, bool instrumentExists)
    {
        var errors = new Dictionary<string, string[]>();
        if (IsTrade(r.Type))
        {
            if (r.InstrumentId is null || !instrumentExists) errors["instrumentId"] = ["A valid instrument is required"];
            if (r.Quantity is null or <= 0) errors["quantity"] = ["Quantity must be greater than 0"];
            if (r.Price is null or < 0) errors["price"] = ["Price must be 0 or more"];
            if (r.Commission is < 0) errors["commission"] = ["Commission can't be negative"];
        }
        else
        {
            if (r.Amount is null or <= 0) errors["amount"] = ["Amount must be greater than 0"];
            if (r.Type == TransactionType.Dividend && (r.InstrumentId is null || !instrumentExists))
                errors["instrumentId"] = ["A valid instrument is required for dividends"];
        }
        return errors.Count > 0 ? errors : null;
    }

    public static void MapTransactions(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/accounts/{accountId:int}").RequireAuthorization();

        static async Task<bool> Owns(AppDbContext db, ClaimsPrincipal u, int accountId)
        {
            var uid = u.FindFirstValue(ClaimTypes.NameIdentifier)!;
            return await db.Accounts.AnyAsync(a => a.Id == accountId && a.UserId == uid);
        }

        g.MapGet("/transactions", async (int accountId, ClaimsPrincipal u, AppDbContext db) =>
        {
            if (!await Owns(db, u, accountId)) return Results.NotFound();
            var list = await (from t in db.Transactions
                              where t.AccountId == accountId
                              join i in db.Instruments on t.InstrumentId equals i.Id into ij
                              from i in ij.DefaultIfEmpty()
                              select new { t, Symbol = i != null ? i.Symbol : null }).ToListAsync();
            return Results.Ok(list.OrderByDescending(x => x.t.Date).ThenByDescending(x => x.t.Id)
                .Select(x => new TransactionDto(x.t.Id, x.t.Type, x.t.Date, x.t.InstrumentId, x.Symbol, x.t.Quantity, x.t.Price, x.t.Commission, x.t.Amount, x.t.Note)));
        });

        g.MapPost("/transactions", async (int accountId, TransactionRequest r, ClaimsPrincipal u, AppDbContext db) =>
        {
            if (!await Owns(db, u, accountId)) return Results.NotFound();
            var exists = r.InstrumentId is not null && await db.Instruments.AnyAsync(i => i.Id == r.InstrumentId);
            if (Validate(r, exists) is { } err) return Results.ValidationProblem(err);

            var t = new Transaction
            {
                AccountId = accountId, Type = r.Type, Date = r.Date, Note = r.Note?.Trim(),
                InstrumentId = IsTrade(r.Type) || r.Type == TransactionType.Dividend ? r.InstrumentId : null,
                Quantity = IsTrade(r.Type) ? r.Quantity : null,
                Price = IsTrade(r.Type) ? r.Price : null,
                Commission = IsTrade(r.Type) ? r.Commission ?? 0 : 0,
                Amount = IsTrade(r.Type) ? 0 : r.Amount!.Value,
            };
            if (IsTrade(t.Type)) t.Amount = PortfolioCalculator.Gross(t);

            var existing = await db.Transactions.Where(x => x.AccountId == accountId).ToListAsync();
            try { PortfolioCalculator.Calculate(existing.Append(t)); }
            catch (OversellException e) { return Results.Conflict(new { error = e.Message }); }

            db.Transactions.Add(t);
            await db.SaveChangesAsync();
            return Results.Created($"/api/accounts/{accountId}/transactions/{t.Id}", new { t.Id });
        });

        g.MapDelete("/transactions/{id:int}", async (int accountId, int id, ClaimsPrincipal u, AppDbContext db) =>
        {
            if (!await Owns(db, u, accountId)) return Results.NotFound();
            var all = await db.Transactions.Where(x => x.AccountId == accountId).ToListAsync();
            var t = all.FirstOrDefault(x => x.Id == id);
            if (t is null) return Results.NotFound();
            try { PortfolioCalculator.Calculate(all.Where(x => x.Id != id)); }
            catch (OversellException e) { return Results.Conflict(new { error = $"Can't delete: a later sell would exceed holdings. {e.Message}" }); }
            db.Transactions.Remove(t);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapGet("/summary", async (int accountId, ClaimsPrincipal u, AppDbContext db) =>
        {
            if (!await Owns(db, u, accountId)) return Results.NotFound();
            var s = PortfolioCalculator.Calculate(await db.Transactions.Where(x => x.AccountId == accountId).ToListAsync());
            var ids = s.Positions.Select(p => p.InstrumentId).ToList();
            var instruments = await db.Instruments.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
            var positions = s.Positions.Select(p =>
            {
                var i = instruments[p.InstrumentId];
                return new PositionDto(p.InstrumentId, i.Symbol, i.Name, i.Currency, p.Quantity, p.AverageCost, p.CostBasis);
            }).ToList();
            return Results.Ok(new SummaryDto(s.Cash, s.TotalDeposits, s.TotalWithdrawals, s.Dividends, s.Fees, s.RealizedPnl, positions));
        });
    }
}
