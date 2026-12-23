namespace Oki.Domain;

// GEM (Global Equities Momentum): each month compare trailing total return of US equities vs ex-US equities
// (relative momentum) and hold the winner only if it beats the bonds/T-bill proxy (absolute momentum), else hold bonds/cash.
public enum GemAsset { EquityUs, EquityExUs, Bonds }

// Per-user instrument selection and parameters. Instruments are user-selected UCITS equivalents available in Poland
// (e.g. CSPX/SXR8 for US equities, EXUS/IWDA-ex for ex-US equities, IBTA/EUNH as the bonds/T-bill/cash proxy).
public class GemConfig
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public int EquityUsInstrumentId { get; set; }
    public int EquityExUsInstrumentId { get; set; }
    public int BondsInstrumentId { get; set; }
    public int LookbackMonths { get; set; } = 12;
    // 12-1 momentum: trailing return skips the most recent month to reduce short-term reversal noise.
    public bool SkipMostRecentMonth { get; set; }
    public int RebalanceDay { get; set; } = 1;
}

// One persisted monthly observation: the trailing returns used and the resulting signal, kept for auditability.
public class GemSignal
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public DateOnly Date { get; set; }
    public decimal EquityUsReturn { get; set; }
    public decimal EquityExUsReturn { get; set; }
    public decimal BondsReturn { get; set; }
    public GemAsset Signal { get; set; }
    public string EngineVersion { get; set; } = "";
}

public record GemMomentumInput(decimal EquityUsReturn, decimal EquityExUsReturn, decimal BondsReturn);

public record GemMonthlyCloses(DateOnly Date, decimal EquityUsClose, decimal EquityExUsClose, decimal BondsClose);

public record GemBacktestPoint(DateOnly Date, GemAsset Holding, decimal StrategyValue, decimal BenchmarkValue);

public record GemBacktestStats(decimal TotalReturnPercent, decimal CagrPercent, decimal MaxDrawdownPercent,
    decimal VolatilityPercent, decimal SharpeRatio);

public record GemBacktestResult(IReadOnlyList<GemBacktestPoint> Curve, GemBacktestStats Strategy, GemBacktestStats Benchmark);

public static class GemCalculator
{
    public const string Version = "gem-v1";
    public const string BacktestVersion = "gem-backtest-v2";
    private const decimal StartingValue = 100m;

    // Relative momentum picks US vs ex-US; absolute momentum requires the winner to beat the bonds/T-bill proxy,
    // otherwise the signal falls back to bonds/cash.
    public static GemAsset ComputeSignal(GemMomentumInput input)
    {
        var usWins = input.EquityUsReturn >= input.EquityExUsReturn;
        var winner = usWins ? GemAsset.EquityUs : GemAsset.EquityExUs;
        var winnerReturn = usWins ? input.EquityUsReturn : input.EquityExUsReturn;
        return winnerReturn > input.BondsReturn ? winner : GemAsset.Bonds;
    }

    // Total return over `months` trailing month-end closes ending at the last element (or one month earlier when
    // `skipMostRecentMonth` is set, i.e. 12-1 momentum). `closes` must be ordered oldest-to-newest. Returns null when
    // there isn't enough history yet.
    public static decimal? TrailingReturn(IReadOnlyList<decimal> closes, int months, bool skipMostRecentMonth)
    {
        var end = skipMostRecentMonth ? closes.Count - 2 : closes.Count - 1;
        if (end < 0 || end >= closes.Count) return null;
        var start = end - months;
        if (start < 0) return null;
        var startClose = closes[start];
        return startClose == 0 ? null : (closes[end] - startClose) / startClose;
    }

    public static GemMomentumInput? MomentumAt(IReadOnlyList<GemMonthlyCloses> closes, int index, int lookbackMonths, bool skipMostRecentMonth)
    {
        var end = index - (skipMostRecentMonth ? 1 : 0);
        var start = end - lookbackMonths;
        if (start < 0) return null;
        var from = closes[start];
        var to = closes[end];
        return new((to.EquityUsClose - from.EquityUsClose) / from.EquityUsClose,
            (to.EquityExUsClose - from.EquityExUsClose) / from.EquityExUsClose,
            (to.BondsClose - from.BondsClose) / from.BondsClose);
    }

    // At the start of each month the holding is decided
    // from trailing returns known at the END of the PRIOR month (no lookahead); a round-trip cost (bps) is charged only
    // when the holding changes. The benchmark is a monthly-rebalanced 50/50 blend of US/ex-US equities.
    public static GemBacktestResult Backtest(IReadOnlyList<GemMonthlyCloses> months, int lookbackMonths,
        bool skipMostRecentMonth, decimal costBps, bool startAfterWarmup = false)
    {
        if (months.Count < 2) throw new ArgumentException("At least two months of closes are required.", nameof(months));

        var usCloses = months.Select(m => m.EquityUsClose).ToList();
        var exUsCloses = months.Select(m => m.EquityExUsClose).ToList();
        var bondsCloses = months.Select(m => m.BondsClose).ToList();

        var curve = new List<GemBacktestPoint>();
        var strategyReturns = new List<decimal>();
        var benchmarkReturns = new List<decimal>();
        decimal strategyValue = StartingValue, benchmarkValue = StartingValue;
        GemAsset? previousHolding = null;
        var costFraction = costBps / 10_000m;

        var firstPeriod = startAfterWarmup ? lookbackMonths + (skipMostRecentMonth ? 2 : 1) : 1;
        if (firstPeriod >= months.Count) throw new ArgumentException("Not enough history after the lookback.", nameof(months));
        for (var i = firstPeriod; i < months.Count; i++)
        {
            // Signal decided from trailing returns ending at month i-1 (the start of this holding period).
            var input = MomentumAt(months, i - 1, lookbackMonths, skipMostRecentMonth);
            var holding = input is null ? GemAsset.Bonds : ComputeSignal(input);

            var assetReturn = holding switch
            {
                GemAsset.EquityUs => (usCloses[i] - usCloses[i - 1]) / usCloses[i - 1],
                GemAsset.EquityExUs => (exUsCloses[i] - exUsCloses[i - 1]) / exUsCloses[i - 1],
                _ => (bondsCloses[i] - bondsCloses[i - 1]) / bondsCloses[i - 1],
            };
            var factor = (1 + assetReturn) * (previousHolding.HasValue && previousHolding.Value != holding ? 1 - costFraction : 1);
            strategyValue *= factor;
            strategyReturns.Add(factor - 1);
            previousHolding = holding;

            var benchReturn = ((usCloses[i] - usCloses[i - 1]) / usCloses[i - 1]
                + (exUsCloses[i] - exUsCloses[i - 1]) / exUsCloses[i - 1]) / 2;
            benchmarkValue *= 1 + benchReturn;
            benchmarkReturns.Add(benchReturn);

            curve.Add(new GemBacktestPoint(months[i].Date, holding, strategyValue, benchmarkValue));
        }

        // Risk-free rate for Sharpe: the average monthly bonds return over the window, annualized.
        var riskFreeAnnual = Enumerable.Range(firstPeriod, bondsCloses.Count - firstPeriod)
            .Average(i => (bondsCloses[i] - bondsCloses[i - 1]) / bondsCloses[i - 1]) * 12;

        return new GemBacktestResult(curve,
            Stats(strategyValue, strategyReturns, riskFreeAnnual),
            Stats(benchmarkValue, benchmarkReturns, riskFreeAnnual));
    }

    private static GemBacktestStats Stats(decimal finalValue, IReadOnlyList<decimal> monthlyReturns, decimal riskFreeAnnual)
    {
        var months = monthlyReturns.Count;
        var totalReturn = finalValue / StartingValue - 1;
        var cagr = months == 0 ? 0m : (decimal)Math.Pow((double)(finalValue / StartingValue), 12.0 / months) - 1;

        var peak = StartingValue;
        var value = StartingValue;
        var maxDrawdown = 0m;
        foreach (var r in monthlyReturns)
        {
            value *= 1 + r;
            if (value > peak) peak = value;
            var drawdown = peak == 0 ? 0 : (peak - value) / peak;
            if (drawdown > maxDrawdown) maxDrawdown = drawdown;
        }

        decimal volatility = 0m;
        if (months > 1)
        {
            var mean = monthlyReturns.Average();
            var variance = monthlyReturns.Sum(r => (r - mean) * (r - mean)) / (months - 1);
            volatility = (decimal)Math.Sqrt((double)variance) * (decimal)Math.Sqrt(12.0);
        }
        var annualizedReturn = months == 0 ? 0m : monthlyReturns.Average() * 12;
        var sharpe = volatility == 0 ? 0m : (annualizedReturn - riskFreeAnnual) / volatility;

        return new GemBacktestStats(totalReturn * 100, cagr * 100, maxDrawdown * 100, volatility * 100, sharpe);
    }
}
