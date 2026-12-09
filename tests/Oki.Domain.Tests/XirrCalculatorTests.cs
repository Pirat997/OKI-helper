using Oki.Domain.Portfolio;

namespace Oki.Domain.Tests;

public class XirrCalculatorTests
{
    [Fact]
    public void Single_year_simple_return_matches_expected_rate()
    {
        var rate = XirrCalculator.Calculate([
            new CashFlow(new DateOnly(2025, 1, 1), -1000m),
            new CashFlow(new DateOnly(2026, 1, 1), 1100m),
        ]);
        Assert.NotNull(rate);
        Assert.Equal(0.10, rate!.Value, 0.01);
    }

    [Fact]
    public void Multiple_contributions_and_terminal_value_solve()
    {
        var rate = XirrCalculator.Calculate([
            new CashFlow(new DateOnly(2024, 1, 1), -1000m),
            new CashFlow(new DateOnly(2025, 1, 1), -1000m),
            new CashFlow(new DateOnly(2026, 1, 1), 2300m),
        ]);
        Assert.NotNull(rate);
        Assert.True(rate > 0);
    }

    [Fact]
    public void Returns_null_without_both_signs()
    {
        Assert.Null(XirrCalculator.Calculate([new CashFlow(new DateOnly(2025, 1, 1), 1000m)]));
        Assert.Null(XirrCalculator.Calculate([
            new CashFlow(new DateOnly(2025, 1, 1), -1000m),
            new CashFlow(new DateOnly(2026, 1, 1), -200m),
        ]));
    }
}
