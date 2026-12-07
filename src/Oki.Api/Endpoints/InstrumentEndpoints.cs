using Microsoft.EntityFrameworkCore;
using Oki.Api.Data;
using Oki.Api.Domain;

namespace Oki.Api.Endpoints;

public record InstrumentRequest(string Symbol, string Name, string? Isin, Market Market, InstrumentType Type, string Currency);
public record InstrumentDto(int Id, string Symbol, string Name, string? Isin, Market Market, InstrumentType Type, string Currency);

public static class InstrumentEndpoints
{
    private static InstrumentDto ToDto(Instrument i) => new(i.Id, i.Symbol, i.Name, i.Isin, i.Market, i.Type, i.Currency);

    private static Dictionary<string, string[]>? Validate(InstrumentRequest r)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(r.Symbol)) errors["symbol"] = ["Symbol is required"];
        if (string.IsNullOrWhiteSpace(r.Name)) errors["name"] = ["Name is required"];
        if (string.IsNullOrWhiteSpace(r.Currency) || r.Currency.Trim().Length != 3) errors["currency"] = ["Currency must be a 3-letter code"];
        return errors.Count > 0 ? errors : null;
    }

    public static void MapInstruments(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/instruments").RequireAuthorization();

        g.MapGet("/", async (AppDbContext db, string? q, InstrumentType? type) =>
        {
            var query = db.Instruments.AsQueryable();
            if (type is not null) query = query.Where(i => i.Type == type);
            if (!string.IsNullOrWhiteSpace(q))
                query = query.Where(i => EF.Functions.Like(i.Symbol, $"%{q}%") || EF.Functions.Like(i.Name, $"%{q}%"));
            var list = await query.OrderBy(i => i.Symbol).ToListAsync();
            return list.Select(ToDto);
        });

        g.MapPost("/", async (InstrumentRequest r, AppDbContext db) =>
        {
            if (Validate(r) is { } err) return Results.ValidationProblem(err);
            var symbol = r.Symbol.Trim().ToUpperInvariant();
            if (await db.Instruments.AnyAsync(i => i.Symbol == symbol && i.Market == r.Market))
                return Results.Conflict(new { error = $"{symbol} already exists on {r.Market}." });
            var i = new Instrument { Symbol = symbol, Name = r.Name.Trim(), Isin = r.Isin?.Trim().ToUpperInvariant(), Market = r.Market, Type = r.Type, Currency = r.Currency.Trim().ToUpperInvariant() };
            db.Instruments.Add(i);
            await db.SaveChangesAsync();
            return Results.Created($"/api/instruments/{i.Id}", ToDto(i));
        });

        g.MapPut("/{id:int}", async (int id, InstrumentRequest r, AppDbContext db) =>
        {
            var i = await db.Instruments.FindAsync(id);
            if (i is null) return Results.NotFound();
            if (Validate(r) is { } err) return Results.ValidationProblem(err);
            var symbol = r.Symbol.Trim().ToUpperInvariant();
            if (await db.Instruments.AnyAsync(x => x.Id != id && x.Symbol == symbol && x.Market == r.Market))
                return Results.Conflict(new { error = $"{symbol} already exists on {r.Market}." });
            i.Symbol = symbol; i.Name = r.Name.Trim(); i.Isin = r.Isin?.Trim().ToUpperInvariant();
            i.Market = r.Market; i.Type = r.Type; i.Currency = r.Currency.Trim().ToUpperInvariant();
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(i));
        });

        g.MapDelete("/{id:int}", async (int id, AppDbContext db) =>
        {
            var i = await db.Instruments.FindAsync(id);
            if (i is null) return Results.NotFound();
            if (await db.Transactions.AnyAsync(t => t.InstrumentId == id))
                return Results.Conflict(new { error = "Instrument is used by transactions." });
            db.Instruments.Remove(i);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}


