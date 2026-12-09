using Microsoft.EntityFrameworkCore;
using Oki.Domain;

namespace Oki.Application;

public record InstrumentRequest(string Symbol, string Name, string? Isin, Market Market, InstrumentType Type, string Currency, string? ProviderSymbol);
public record InstrumentDto(int Id, string Symbol, string Name, string? Isin, Market Market, InstrumentType Type, string Currency, bool CanEdit, string ProviderSymbol);

public class InstrumentService(IAppDbContext db, ICurrentUser user)
{
    // Shared catalog: anyone can add, but only the creator or an admin can change or delete an entry.
    private bool CanEdit(Instrument i) => user.IsAdmin || (i.CreatedByUserId is not null && i.CreatedByUserId == user.UserIdOrNull);
    private const string NotAllowed = "Only the creator of an instrument or an admin can change it.";

    // Default provider symbol when not explicitly overridden: GPW stocks use the Yahoo ".WA" suffix, US symbols
    // are used as-is; "Other" (e.g. UCITS ETFs on Xetra/Amsterdam) must be set explicitly (e.g. "VWCE.DE").
    public static string DefaultProviderSymbol(Market market, string symbol) => market switch
    {
        Market.GPW => $"{symbol}.WA",
        _ => symbol,
    };

    private InstrumentDto ToDto(Instrument i) =>
        new(i.Id, i.Symbol, i.Name, i.Isin, i.Market, i.Type, i.Currency, CanEdit(i), i.ProviderSymbol ?? DefaultProviderSymbol(i.Market, i.Symbol));

    private static Dictionary<string, string[]>? Validate(InstrumentRequest r)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(r.Symbol)) errors["symbol"] = ["Symbol is required"];
        if (string.IsNullOrWhiteSpace(r.Name)) errors["name"] = ["Name is required"];
        if (string.IsNullOrWhiteSpace(r.Currency) || r.Currency.Trim().Length != 3) errors["currency"] = ["Currency must be a 3-letter code"];
        return errors.Count > 0 ? errors : null;
    }

    public async Task<IReadOnlyList<InstrumentDto>> ListAsync(string? q, InstrumentType? type)
    {
        var query = db.Instruments.AsQueryable();
        if (type is not null) query = query.Where(i => i.Type == type);
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(i => EF.Functions.Like(i.Symbol, $"%{q}%") || EF.Functions.Like(i.Name, $"%{q}%"));
        var list = await query.OrderBy(i => i.Symbol).ToListAsync();
        return list.Select(ToDto).ToList();
    }

    public async Task<Result<InstrumentDto>> CreateAsync(InstrumentRequest r)
    {
        if (Validate(r) is { } err) return Result<InstrumentDto>.Invalid(err);
        var symbol = r.Symbol.Trim().ToUpperInvariant();
        if (await db.Instruments.AnyAsync(i => i.Symbol == symbol && i.Market == r.Market))
            return Result<InstrumentDto>.Conflict($"{symbol} already exists on {r.Market}.");
        var i = new Instrument
        {
            Symbol = symbol, Name = r.Name.Trim(), Isin = r.Isin?.Trim().ToUpperInvariant(), Market = r.Market, Type = r.Type,
            Currency = r.Currency.Trim().ToUpperInvariant(), CreatedByUserId = user.UserId,
            ProviderSymbol = string.IsNullOrWhiteSpace(r.ProviderSymbol) ? null : r.ProviderSymbol.Trim(),
        };
        db.Instruments.Add(i);
        await db.SaveChangesAsync();
        return Result<InstrumentDto>.Ok(ToDto(i));
    }

    public async Task<Result<InstrumentDto>> UpdateAsync(int id, InstrumentRequest r)
    {
        var i = await db.Instruments.FindAsync(id);
        if (i is null) return Result<InstrumentDto>.NotFound();
        if (!CanEdit(i)) return Result<InstrumentDto>.Forbidden(NotAllowed);
        if (Validate(r) is { } err) return Result<InstrumentDto>.Invalid(err);
        var symbol = r.Symbol.Trim().ToUpperInvariant();
        if (await db.Instruments.AnyAsync(x => x.Id != id && x.Symbol == symbol && x.Market == r.Market))
            return Result<InstrumentDto>.Conflict($"{symbol} already exists on {r.Market}.");
        i.Symbol = symbol; i.Name = r.Name.Trim(); i.Isin = r.Isin?.Trim().ToUpperInvariant();
        i.Market = r.Market; i.Type = r.Type; i.Currency = r.Currency.Trim().ToUpperInvariant();
        i.ProviderSymbol = string.IsNullOrWhiteSpace(r.ProviderSymbol) ? null : r.ProviderSymbol.Trim();
        await db.SaveChangesAsync();
        return Result<InstrumentDto>.Ok(ToDto(i));
    }

    public async Task<Result<None>> DeleteAsync(int id)
    {
        var i = await db.Instruments.FindAsync(id);
        if (i is null) return Result<None>.NotFound();
        if (!CanEdit(i)) return Result<None>.Forbidden(NotAllowed);
        if (await db.Transactions.AnyAsync(t => t.InstrumentId == id))
            return Result<None>.Conflict("Instrument is used by transactions.");
        db.Instruments.Remove(i);
        await db.SaveChangesAsync();
        return Result<None>.Ok(default);
    }
}
