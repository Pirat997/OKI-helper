using Microsoft.EntityFrameworkCore;
using Oki.Application.Quotes;
using Oki.Domain;

namespace Oki.Application;

public record SearchResultDto(int? InstrumentId, string Symbol, string Name, string Market, string Type, string Currency,
    string ProviderSymbol, string? Exchange, bool InWatchlist);
public record WatchlistItemDto(int InstrumentId, string Symbol, string Name, string Market, string Type, string Currency,
    string ProviderSymbol, decimal? Price, decimal? Change, decimal? ChangePercent, DateTimeOffset? Time);
public record ImportInstrumentRequest(string ProviderSymbol, string Symbol, string Name, string Market, string Type, string? Currency, bool Watch);

// Per-user watchlist over the shared instrument catalog, plus symbol search (catalog first, then the external provider).
public class WatchlistService(IAppDbContext db, ICurrentUser user, IQuoteProvider quotes, ISymbolSearch search, IClock clock)
{
    private static string Provider(Instrument i) => i.ProviderSymbol ?? InstrumentService.DefaultProviderSymbol(i.Market, i.Symbol);

    public Task<IReadOnlyList<SearchResultDto>> SearchAsync(string? q, CancellationToken ct) =>
        SearchAsync(q, user.UserId, ct);

    public Task<IReadOnlyList<SearchResultDto>> SearchPublicAsync(string? q, CancellationToken ct) =>
        SearchAsync(q, null, ct);

    private async Task<IReadOnlyList<SearchResultDto>> SearchAsync(string? q, string? userId, CancellationToken ct)
    {
        q = q?.Trim();
        var watched = userId is null ? [] : await db.WatchlistItems.Where(w => w.UserId == userId).Select(w => w.InstrumentId).ToListAsync(ct);
        var query = db.Instruments.AsQueryable();
        if (userId is null) query = query.Where(i => i.CreatedByUserId == null);
        if (!string.IsNullOrEmpty(q))
            query = query.Where(i => EF.Functions.Like(i.Symbol, $"%{q}%") || EF.Functions.Like(i.Name, $"%{q}%")
                || (i.ProviderSymbol != null && EF.Functions.Like(i.ProviderSymbol, $"%{q}%"))
                || (i.Isin != null && EF.Functions.Like(i.Isin, $"%{q}%")));
        var catalog = await query.OrderBy(i => i.Symbol).Take(200).ToListAsync(ct);
        var results = catalog
            .Select(i => new SearchResultDto(userId is null ? null : i.Id, i.Symbol, i.Name, i.Market.ToString(), i.Type.ToString(),
                i.Currency, Provider(i), null, watched.Contains(i.Id)))
            .OrderByDescending(r => r.InWatchlist).ThenBy(r => r.Symbol).ToList();

        if (q is { Length: >= 2 })
        {
            var known = results.Select(r => r.ProviderSymbol.ToUpperInvariant()).ToHashSet();
            foreach (var m in await search.SearchAsync(q, ct))
                if (known.Add(m.ProviderSymbol.ToUpperInvariant()))
                    results.Add(new SearchResultDto(null, m.Symbol, m.Name, m.Market, m.Type, m.Currency, m.ProviderSymbol, m.Exchange, false));
        }
        return results;
    }

    public async Task<IReadOnlyList<WatchlistItemDto>> ListAsync(CancellationToken ct)
    {
        var items = await (from w in db.WatchlistItems where w.UserId == user.UserId
                           join i in db.Instruments on w.InstrumentId equals i.Id
                           orderby i.Symbol select i).ToListAsync(ct);
        // Providers are thread-safe; the DbContext is not touched while quotes are fetched.
        var fetched = await Task.WhenAll(items.Select(i => quotes.GetQuoteAsync(Provider(i), ct)));
        return items.Select((i, n) => new WatchlistItemDto(i.Id, i.Symbol, i.Name, i.Market.ToString(), i.Type.ToString(), i.Currency,
            Provider(i), fetched[n]?.Price, fetched[n]?.Change, fetched[n]?.ChangePercent, fetched[n]?.Time)).ToList();
    }

    public async Task<Result<None>> AddAsync(int instrumentId, CancellationToken ct)
    {
        if (!await db.Instruments.AnyAsync(i => i.Id == instrumentId, ct)) return Result<None>.NotFound();
        await EnsureWatchedAsync(instrumentId, ct);
        return Result<None>.Ok(default);
    }

    public async Task<Result<None>> RemoveAsync(int instrumentId, CancellationToken ct)
    {
        var item = await db.WatchlistItems.FirstOrDefaultAsync(w => w.UserId == user.UserId && w.InstrumentId == instrumentId, ct);
        if (item is null) return Result<None>.NotFound();
        db.WatchlistItems.Remove(item);
        await db.SaveChangesAsync(ct);
        return Result<None>.Ok(default);
    }

    // Picks an external search hit: reuses the catalog entry if it exists, otherwise creates it (currency comes from a live quote
    // when available, since search results only carry a guess).
    public async Task<Result<InstrumentDto>> ImportAsync(ImportInstrumentRequest r, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(r.ProviderSymbol)) errors["providerSymbol"] = ["Provider symbol is required"];
        if (!Enum.TryParse<Market>(r.Market, true, out var market)) errors["market"] = ["Unknown market"];
        if (!Enum.TryParse<InstrumentType>(r.Type, true, out var type)) errors["type"] = ["Unknown type"];
        if (string.IsNullOrWhiteSpace(r.Name)) errors["name"] = ["Name is required"];
        if (errors.Count > 0) return Result<InstrumentDto>.Invalid(errors);

        var provider = r.ProviderSymbol.Trim();
        var existing = (await db.Instruments.ToListAsync(ct)).FirstOrDefault(i => string.Equals(Provider(i), provider, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            var quote = await quotes.GetQuoteAsync(provider, ct);
            var currency = (quote?.Currency ?? r.Currency ?? "").Trim();
            if (currency == "GBp") return Result<InstrumentDto>.Invalid(new() { ["currency"] = ["Pence-quoted (GBp) instruments are not supported"] });
            if (currency.Length != 3) return Result<InstrumentDto>.Invalid(new() { ["currency"] = ["Currency could not be determined"] });

            var symbol = r.Symbol.Trim().ToUpperInvariant();
            // (Symbol, Market) is unique: a clash with another listing (e.g. VWCE.DE vs VWCE.L) falls back to the full provider symbol.
            if (await db.Instruments.AnyAsync(i => i.Symbol == symbol && i.Market == market, ct)) symbol = provider.ToUpperInvariant();
            existing = new Instrument
            {
                Symbol = symbol, Name = r.Name.Trim(), Market = market, Type = type, Currency = currency.ToUpperInvariant(),
                CreatedByUserId = user.UserId,
                ProviderSymbol = provider == InstrumentService.DefaultProviderSymbol(market, symbol) ? null : provider,
            };
            db.Instruments.Add(existing);
            await db.SaveChangesAsync(ct);
        }
        if (r.Watch) await EnsureWatchedAsync(existing.Id, ct);
        return Result<InstrumentDto>.Ok(new InstrumentDto(existing.Id, existing.Symbol, existing.Name, existing.Isin, existing.Market, existing.Type,
            existing.Currency, user.IsAdmin || existing.CreatedByUserId == user.UserIdOrNull, Provider(existing)));
    }

    private async Task EnsureWatchedAsync(int instrumentId, CancellationToken ct)
    {
        if (await db.WatchlistItems.AnyAsync(w => w.UserId == user.UserId && w.InstrumentId == instrumentId, ct)) return;
        db.WatchlistItems.Add(new WatchlistItem { UserId = user.UserId, InstrumentId = instrumentId, CreatedAt = clock.UtcNow.UtcDateTime });
        await db.SaveChangesAsync(ct);
    }
}
