using System.Text.RegularExpressions;
using Oki.Domain;

namespace Oki.Application;

public record PublicGemConfig(string? EquityUsSymbol, string? EquityExUsSymbol, string? BondsSymbol,
    int LookbackMonths = 12, bool SkipMostRecentMonth = false);

public record PublicGemBacktestRequest(string? EquityUsSymbol, string? EquityExUsSymbol, string? BondsSymbol,
    int LookbackMonths = 12, bool SkipMostRecentMonth = false, int? Months = null, decimal CostBps = 10)
    : PublicGemConfig(EquityUsSymbol, EquityExUsSymbol, BondsSymbol, LookbackMonths, SkipMostRecentMonth);

public record PublicGemSignal(GemSignalDto CurrentSignal, IReadOnlyList<GemSignalDto> History);

public partial class PublicGemService(GemMarketHistory market)
{
    [GeneratedRegex(@"^[A-Z0-9^][A-Z0-9.\-=^]{0,23}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ProviderTicker();

    public async Task<Result<PublicGemSignal>> SignalAsync(PublicGemConfig config, CancellationToken ct)
    {
        var (symbols, errors) = Validate(config);
        if (errors.Count > 0) return Result<PublicGemSignal>.Invalid(errors);
        var end = market.LastCompletedMonth;
        var histories = await market.FetchAsync(symbols, ct);
        var closes = GemMarketHistory.Align(histories, end);
        var required = RequiredCloses(config);
        if (closes.Count < required)
            return Result<PublicGemSignal>.Invalid(MissingHistory(symbols, histories, closes.Count, required, end));

        var signals = Enumerable.Range(required - 1, closes.Count - required + 1).Select(i =>
        {
            var input = GemCalculator.MomentumAt(closes, i, config.LookbackMonths, config.SkipMostRecentMonth)!;
            return new GemSignalDto(closes[i].Date.AddMonths(1).AddDays(-1), input.EquityUsReturn,
                input.EquityExUsReturn, input.BondsReturn, GemCalculator.ComputeSignal(input), GemCalculator.Version);
        }).ToArray();
        return Result<PublicGemSignal>.Ok(new(signals[^1], signals));
    }

    public async Task<Result<GemBacktestResult>> BacktestAsync(PublicGemBacktestRequest request, CancellationToken ct)
    {
        var (symbols, errors) = Validate(request);
        if (request.Months is < 1 or > 60) errors["months"] = ["Choose 1 to 60 months, or leave blank for all available history."];
        if (request.CostBps is < 0 or > 1000) errors["costBps"] = ["Enter a cost between 0 and 1,000 basis points."];
        if (errors.Count > 0) return Result<GemBacktestResult>.Invalid(errors);

        var histories = await market.FetchAsync(symbols, ct);
        var closes = GemMarketHistory.Align(histories);
        var warmup = RequiredCloses(request);
        if (closes.Count <= warmup)
            return Result<GemBacktestResult>.Invalid(MissingHistory(symbols, histories, closes.Count,
                warmup + 1, closes.Count == 0 ? market.LastCompletedMonth : closes[^1].Date));

        if (request.Months is int months) closes = closes.TakeLast(months + warmup).ToList();
        return Result<GemBacktestResult>.Ok(GemCalculator.Backtest(closes, request.LookbackMonths,
            request.SkipMostRecentMonth, request.CostBps, startAfterWarmup: true));
    }

    private static int RequiredCloses(PublicGemConfig config) => config.LookbackMonths + (config.SkipMostRecentMonth ? 2 : 1);

    private static (string[] Symbols, Dictionary<string, string[]> Errors) Validate(PublicGemConfig config)
    {
        string?[] input = [config.EquityUsSymbol, config.EquityExUsSymbol, config.BondsSymbol];
        string[] fields = ["equityUsSymbol", "equityExUsSymbol", "bondsSymbol"];
        var symbols = input.Select(s => s?.Trim().ToUpperInvariant() ?? "").ToArray();
        var errors = new Dictionary<string, string[]>();
        for (var i = 0; i < symbols.Length; i++)
            if (!ProviderTicker().IsMatch(symbols[i]))
                errors[fields[i]] = ["Select an instrument with a valid provider ticker."];
        if (errors.Count == 0 && symbols.Distinct().Count() != 3)
            errors["instruments"] = ["Choose three different instruments."];
        if (config.LookbackMonths is < 1 or > 36)
            errors["lookbackMonths"] = ["Choose between 1 and 36 months."];
        return (symbols, errors);
    }

    private static Dictionary<string, string[]> MissingHistory(string[] symbols, Dictionary<DateOnly, decimal>[] histories,
        int available, int required, DateOnly end)
    {
        var missing = symbols.Where((_, i) => Enumerable.Range(0, required)
            .Any(offset => !histories[i].ContainsKey(end.AddMonths(-offset))));
        return new()
        {
            ["history"] = [$"Found {available} consecutive shared monthly closes through {end:MMMM yyyy}; {required} are needed. " +
                $"Missing or unavailable history: {string.Join(", ", missing)}. Try a listing with a longer history or retry if the provider is unavailable."]
        };
    }
}
