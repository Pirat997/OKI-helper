using Microsoft.EntityFrameworkCore;
using Oki.Application.Quotes;

namespace Oki.Application;

public record MarketItem(string Symbol, string Name, string Market, string Type, string Currency, decimal? Price, decimal? Change, decimal? ChangePercent, DateTimeOffset? Time);
public record HistoryDto(string Symbol, string Name, string Currency, string Range, IReadOnlyList<PricePoint> Points);

public class MarketService(IQuoteProvider quotes, IAppDbContext db)
{
    private record Def(string Symbol, string Name, string Market, string Type, string ProviderSymbol, string Currency);

    private static readonly Def[] Defaults =
    [
        new("PKN", "Orlen", "GPW", "Stock", "PKN.WA", "PLN"),
        new("PKO", "PKO Bank Polski", "GPW", "Stock", "PKO.WA", "PLN"),
        new("PZU", "PZU", "GPW", "Stock", "PZU.WA", "PLN"),
        new("PEO", "Bank Pekao", "GPW", "Stock", "PEO.WA", "PLN"),
        new("KGH", "KGHM", "GPW", "Stock", "KGH.WA", "PLN"),
        new("CDR", "CD Projekt", "GPW", "Stock", "CDR.WA", "PLN"),
        new("AAPL", "Apple", "US", "Stock", "AAPL", "USD"),
        new("MSFT", "Microsoft", "US", "Stock", "MSFT", "USD"),
        new("NVDA", "NVIDIA", "US", "Stock", "NVDA", "USD"),
        new("AMZN", "Amazon", "US", "Stock", "AMZN", "USD"),
        new("GOOGL", "Alphabet", "US", "Stock", "GOOGL", "USD"),
        new("SPY", "SPDR S&P 500 ETF", "US", "ETF", "SPY", "USD"),
        new("VOO", "Vanguard S&P 500 ETF", "US", "ETF", "VOO", "USD"),
        new("QQQ", "Invesco QQQ (Nasdaq-100)", "US", "ETF", "QQQ", "USD"),
        new("VWCE", "Vanguard FTSE All-World UCITS (Xetra)", "EU", "ETF", "VWCE.DE", "EUR"),
        new("SXR8", "iShares Core S&P 500 UCITS (Xetra)", "EU", "ETF", "SXR8.DE", "EUR"),
        new("IWDA", "iShares Core MSCI World UCITS (Amsterdam)", "EU", "ETF", "IWDA.AS", "EUR"),
        new("ETFBW20TR", "Beta ETF WIG20TR", "GPW", "ETF", "ETFBW20TR.WA", "PLN"),
        new("ETFBM40TR", "Beta ETF mWIG40TR", "GPW", "ETF", "ETFBM40TR.WA", "PLN"),
    ];

    public async Task<IReadOnlyList<MarketItem>> OverviewAsync(CancellationToken ct)
    {
        return await Task.WhenAll(Defaults.Select(async d =>
        {
            var instrument = await db.Instruments.FirstOrDefaultAsync(i => i.ProviderSymbol == d.ProviderSymbol || i.Symbol == d.Symbol, ct);
            if (instrument is not null)
            {
                var bar = await db.PriceBars.Where(p => p.InstrumentId == instrument.Id)
                    .OrderByDescending(p => p.Date).FirstOrDefaultAsync(ct);
                if (bar is not null)
                {
                    var previous = await db.PriceBars.Where(p => p.InstrumentId == instrument.Id && p.Date < bar.Date)
                        .OrderByDescending(p => p.Date).Select(p => (decimal?)(p.AdjClose ?? p.Close)).FirstOrDefaultAsync(ct);
                    var change = previous is > 0 ? bar.Close - previous : null;
                    var changePct = previous is > 0 ? (bar.Close - previous) / previous * 100 : null;
                    return new MarketItem(d.Symbol, d.Name, d.Market, d.Type, bar.Currency,
                        bar.Close, change, changePct, null);
                }
            }
            var q = await quotes.GetQuoteAsync(d.ProviderSymbol, ct);
            return new MarketItem(d.Symbol, d.Name, d.Market, d.Type, q?.Currency ?? d.Currency,
                q?.Price, q?.Change, q?.ChangePercent, q?.Time);
        }));
    }

    // Only the known default symbols are served, so this can't be used as an open proxy.
    public async Task<Result<HistoryDto>> HistoryAsync(string symbol, string range, CancellationToken ct)
    {
        var d = Defaults.FirstOrDefault(x => x.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase));
        if (d is null) return Result<HistoryDto>.NotFound();

        var instrument = await db.Instruments.FirstOrDefaultAsync(i => i.ProviderSymbol == d.ProviderSymbol || i.Symbol == d.Symbol, ct);
        if (instrument is not null)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var since = range switch
            {
                "1m" => today.AddMonths(-1), "6m" => today.AddMonths(-6), "1y" => today.AddYears(-1),
                "5y" => today.AddYears(-5), _ => DateOnly.MinValue
            };
            var persisted = await db.PriceBars.Where(p => p.InstrumentId == instrument.Id && p.Date >= since)
                .OrderBy(p => p.Date).Select(p => new PricePoint(p.Date, p.AdjClose ?? p.Close)).ToListAsync(ct);
            if (persisted.Count > 0) return Result<HistoryDto>.Ok(new HistoryDto(d.Symbol, d.Name, d.Currency, range, persisted));
        }

        var points = await quotes.GetHistoryAsync(d.ProviderSymbol, range, ct);
        if (points is null) return Result<HistoryDto>.Unavailable("Price history is currently unavailable.");
        return Result<HistoryDto>.Ok(new HistoryDto(d.Symbol, d.Name, d.Currency, range, points));
    }
}
