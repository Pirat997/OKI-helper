using Oki.Application.Quotes;

namespace Oki.Infrastructure.Quotes;

public class CompositeQuoteProvider(YahooQuoteProvider yahoo, StooqQuoteProvider stooq) : IQuoteProvider
{
    public async Task<Quote?> GetQuoteAsync(string providerSymbol, CancellationToken ct = default)
    {
        return await yahoo.GetQuoteAsync(providerSymbol, ct) ?? await stooq.GetQuoteAsync(providerSymbol, ct);
    }

    public async Task<IReadOnlyList<PricePoint>?> GetHistoryAsync(string providerSymbol, string range, CancellationToken ct = default)
    {
        return await yahoo.GetHistoryAsync(providerSymbol, range, ct) ?? await stooq.GetHistoryAsync(providerSymbol, range, ct);
    }
}
