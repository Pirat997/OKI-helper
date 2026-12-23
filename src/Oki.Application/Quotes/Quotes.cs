namespace Oki.Application.Quotes;

public record Quote(string Symbol, string Name, string Currency, decimal Price, decimal? PreviousClose, DateTimeOffset? Time)
{
    public decimal? Change => PreviousClose is > 0 ? Price - PreviousClose : null;
    public decimal? ChangePercent => PreviousClose is > 0 ? (Price - PreviousClose) / PreviousClose * 100 : null;
}

public record PricePoint(DateOnly Date, decimal Close);

public interface IQuoteProvider
{
    Task<Quote?> GetQuoteAsync(string providerSymbol, CancellationToken ct = default);
    Task<IReadOnlyList<PricePoint>?> GetHistoryAsync(string providerSymbol, string range, CancellationToken ct = default);
}

public interface IFxProvider
{
    Task<IReadOnlyList<FxQuote>> GetRatesAsync(DateOnly date, CancellationToken ct = default);
}

public record FxQuote(string Currency, decimal Mid);

public static class HistoryRanges
{
    public const string GemDaily = "gem-daily";
    private static readonly HashSet<string> Valid = ["1m", "6m", "1y", "5y", "max"];
    public static bool IsValid(string range) => Valid.Contains(range);
}

public record SymbolMatch(string ProviderSymbol, string Symbol, string Name, string Exchange, string Market, string Type, string Currency);

public interface ISymbolSearch
{
    Task<IReadOnlyList<SymbolMatch>> SearchAsync(string query, CancellationToken ct = default);
}
