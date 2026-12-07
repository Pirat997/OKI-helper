using Oki.Api.Quotes;

namespace Oki.Api.Endpoints;

public record MarketItem(string Symbol, string Name, string Market, string Type, string Currency, decimal? Price, decimal? Change, decimal? ChangePercent, DateTimeOffset? Time);

public static class MarketEndpoints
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

    public static void MapMarket(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/market/overview", async (IQuoteProvider quotes, CancellationToken ct) =>
        {
            var items = await Task.WhenAll(Defaults.Select(async d =>
            {
                var q = await quotes.GetQuoteAsync(d.ProviderSymbol, ct);
                return new MarketItem(d.Symbol, d.Name, d.Market, d.Type, q?.Currency ?? d.Currency,
                    q?.Price, q?.Change, q?.ChangePercent, q?.Time);
            }));
            return items;
        });

        // Only the known default symbols are served, so this can't be used as an open proxy.
        app.MapGet("/api/market/history/{symbol}", async (string symbol, string? range, IQuoteProvider quotes, CancellationToken ct) =>
        {
            range ??= "1y";
            if (!YahooQuoteProvider.IsValidRange(range)) return Results.BadRequest(new { error = "range must be 1m, 6m, 1y, 5y or max" });
            var d = Defaults.FirstOrDefault(x => x.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase));
            if (d is null) return Results.NotFound();
            var points = await quotes.GetHistoryAsync(d.ProviderSymbol, range, ct);
            if (points is null) return Results.StatusCode(StatusCodes.Status502BadGateway);
            return Results.Ok(new { d.Symbol, d.Name, d.Currency, range, points });
        });
    }
}
