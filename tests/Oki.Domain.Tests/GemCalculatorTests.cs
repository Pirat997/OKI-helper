namespace Oki.Domain.Tests;

public class GemCalculatorTests
{
    [Fact]
    public void Us_winner_beating_bonds_is_held()
    {
        var signal = GemCalculator.ComputeSignal(new GemMomentumInput(0.15m, 0.05m, 0.02m));
        Assert.Equal(GemAsset.EquityUs, signal);
    }

    [Fact]
    public void ExUs_winner_beating_bonds_is_held()
    {
        var signal = GemCalculator.ComputeSignal(new GemMomentumInput(0.05m, 0.15m, 0.02m));
        Assert.Equal(GemAsset.EquityExUs, signal);
    }

    [Fact]
    public void Winner_losing_to_bonds_falls_back_to_bonds()
    {
        var signal = GemCalculator.ComputeSignal(new GemMomentumInput(-0.05m, -0.10m, 0.01m));
        Assert.Equal(GemAsset.Bonds, signal);
    }

    [Fact]
    public void Tie_prefers_us_by_convention()
    {
        var signal = GemCalculator.ComputeSignal(new GemMomentumInput(0.05m, 0.05m, 0.01m));
        Assert.Equal(GemAsset.EquityUs, signal);
    }

    [Fact]
    public void Trailing_return_needs_full_lookback_history()
    {
        var closes = Enumerable.Range(0, 12).Select(i => 100m + i).ToList(); // 12 points (indices 0..11), need index 0..12
        Assert.Null(GemCalculator.TrailingReturn(closes, 12, false));

        closes.Add(112m); // 13 points now available (index 0..12 spans 12 months)
        var ret = GemCalculator.TrailingReturn(closes, 12, false);
        Assert.NotNull(ret);
        Assert.Equal((112m - 100m) / 100m, ret!.Value);
    }

    [Fact]
    public void Skip_most_recent_month_uses_one_month_earlier_window()
    {
        // Closes: index 0..13 are 100..113; skipping the most recent month ends the window at index 12 (close 112).
        var closes = Enumerable.Range(0, 14).Select(i => 100m + i).ToList();
        var skipped = GemCalculator.TrailingReturn(closes, 12, true);
        Assert.NotNull(skipped);
        Assert.Equal((112m - 100m) / 100m, skipped!.Value);
    }

    [Fact]
    public void Backtest_rotates_into_the_winning_asset_after_lookback_history_builds_up()
    {
        // 14 months: US equities trend steadily up, ex-US and bonds flat, lookback = 3 to keep the fixture small.
        var months = new List<GemMonthlyCloses>();
        for (var i = 0; i < 14; i++)
            months.Add(new GemMonthlyCloses(new DateOnly(2024, 1, 1).AddMonths(i), 100m + i * 5, 100m, 100m));

        var result = GemCalculator.Backtest(months, lookbackMonths: 3, skipMostRecentMonth: false, costBps: 0);

        Assert.Equal(13, result.Curve.Count); // one point per month after the first
        // Once enough history accumulates (after `lookbackMonths` + 1 points), US equities should win every month.
        Assert.All(result.Curve.Skip(4), p => Assert.Equal(GemAsset.EquityUs, p.Holding));
        Assert.True(result.Strategy.TotalReturnPercent > result.Benchmark.TotalReturnPercent);
    }

    [Fact]
    public void Backtest_charges_cost_only_when_holding_changes()
    {
        var months = new List<GemMonthlyCloses>();
        for (var i = 0; i < 6; i++)
            months.Add(new GemMonthlyCloses(new DateOnly(2024, 1, 1).AddMonths(i), 100m + i, 100m, 100m));

        var free = GemCalculator.Backtest(months, lookbackMonths: 1, skipMostRecentMonth: false, costBps: 0);
        var costly = GemCalculator.Backtest(months, lookbackMonths: 1, skipMostRecentMonth: false, costBps: 100);

        // Same holdings sequence but costly should never outperform the cost-free run.
        Assert.True(costly.Strategy.TotalReturnPercent <= free.Strategy.TotalReturnPercent);
    }

    [Fact]
    public void Backtest_requires_at_least_two_months()
    {
        var months = new List<GemMonthlyCloses> { new(new DateOnly(2024, 1, 1), 100m, 100m, 100m) };
        Assert.Throws<ArgumentException>(() => GemCalculator.Backtest(months, 12, false, 0));
    }
}
