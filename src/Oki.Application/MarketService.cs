using Microsoft.EntityFrameworkCore;
using Oki.Application.Quotes;
using Oki.Domain;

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


    // Live quotes are fetched in parallel (providers are thread-safe); the DbContext is only used sequentially.
    // Persisted price bars are an outage fallback only, so a successful provider call always wins.
    public async Task<IReadOnlyList<MarketItem>> OverviewAsync(CancellationToken ct)
    {
        var live = await Task.WhenAll(Defaults.Select(d => quotes.GetQuoteAsync(d.ProviderSymbol, ct)));
        var items = new List<MarketItem>();
        for (var n = 0; n < Defaults.Length; n++)
        {
            var d = Defaults[n];
            var q = live[n];
            if (q is not null)
            {
                items.Add(new MarketItem(d.Symbol, d.Name, d.Market, d.Type, q.Currency, q.Price, q.Change, q.ChangePercent, q.Time));
                continue;
            }
            var bars = await LastBarsAsync(d, ct);
            items.Add(bars is { Count: > 0 }
                ? new MarketItem(d.Symbol, d.Name, d.Market, d.Type, d.Currency, bars[0].Close,
                    bars.Count > 1 ? bars[0].Close - bars[1].Close : null,
                    bars.Count > 1 && bars[1].Close > 0 ? (bars[0].Close - bars[1].Close) / bars[1].Close * 100 : null, null)
                : new MarketItem(d.Symbol, d.Name, d.Market, d.Type, d.Currency, null, null, null, null));
        }
        return items;
    }

    private async Task<int?> InstrumentIdAsync(Def d, CancellationToken ct)
    {
        var candidates = await db.Instruments.Where(i => i.Symbol == d.Symbol || i.ProviderSymbol == d.ProviderSymbol).ToListAsync(ct);
        return candidates.FirstOrDefault(i => (i.ProviderSymbol ?? InstrumentService.DefaultProviderSymbol(i.Market, i.Symbol)) == d.ProviderSymbol)?.Id;
    }

    private async Task<List<PriceBar>?> LastBarsAsync(Def d, CancellationToken ct)
    {
        if (await InstrumentIdAsync(d, ct) is not { } id) return null;
        return await db.PriceBars.Where(p => p.InstrumentId == id).OrderByDescending(p => p.Date).Take(2).ToListAsync(ct);
    }

    // Only the known default symbols are served, so this can't be used as an open proxy.
    public async Task<Result<HistoryDto>> HistoryAsync(string symbol, string range, CancellationToken ct)
    {
        var d = Defaults.FirstOrDefault(x => x.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase));
        if (d is null) return Result<HistoryDto>.NotFound();

        var points = await quotes.GetHistoryAsync(d.ProviderSymbol, range, ct);
        if (points is null && await InstrumentIdAsync(d, ct) is { } id)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var since = range switch
            {
                "1m" => today.AddMonths(-1), "6m" => today.AddMonths(-6), "1y" => today.AddYears(-1),
                "5y" => today.AddYears(-5), _ => DateOnly.MinValue,
            };
            var persisted = await db.PriceBars.Where(p => p.InstrumentId == id && p.Date >= since).OrderBy(p => p.Date)
                .Select(p => new PricePoint(p.Date, p.AdjClose ?? p.Close)).ToListAsync(ct);
            if (persisted.Count > 0) points = persisted;
        }
        if (points is null) return Result<HistoryDto>.Unavailable("Price history is currently unavailable.");
        return Result<HistoryDto>.Ok(new HistoryDto(d.Symbol, d.Name, d.Currency, range, points));
    }
}

