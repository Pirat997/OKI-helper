using Oki.Domain;
using Oki.Domain.Portfolio;

namespace Oki.Domain.Tests;

public class PortfolioCalculatorTests
{
    private static Transaction Tx(int id, TransactionType type, string date, int? inst = null, decimal? qty = null, decimal? price = null, decimal commission = 0, decimal amount = 0) =>
        new() { Id = id, Type = type, Date = DateOnly.Parse(date), InstrumentId = inst, Quantity = qty, Price = price, Commission = commission, Amount = amount };

    [Fact]
    public void Average_cost_includes_commission_and_weights_buys()
    {
        var s = PortfolioCalculator.Calculate([
            Tx(1, TransactionType.Deposit, "2026-01-01", amount: 10000),
            Tx(2, TransactionType.Buy, "2026-01-02", 1, 10, 100, commission: 5),
            Tx(3, TransactionType.Buy, "2026-01-03", 1, 10, 120, commission: 5),
        ]);
        var p = Assert.Single(s.Positions);
        Assert.Equal(20, p.Quantity);
        Assert.Equal(2210m, p.CostBasis);
        Assert.Equal(110.5m, p.AverageCost);
        Assert.Equal(10000 - 2210m, s.Cash);
    }

    [Fact]
    public void Sell_realizes_pnl_and_keeps_average_cost()
    {
        var s = PortfolioCalculator.Calculate([
            Tx(1, TransactionType.Buy, "2026-01-02", 1, 10, 100),
            Tx(2, TransactionType.Sell, "2026-02-01", 1, 4, 150, commission: 2),
            Tx(3, TransactionType.Dividend, "2026-02-02", 1, amount: 20),
            Tx(4, TransactionType.Fee, "2026-02-03", amount: 3),
        ]);
        Assert.Equal(4 * 150 - 2 - 4 * 100m, s.RealizedPnl);
        var p = Assert.Single(s.Positions);
        Assert.Equal(6, p.Quantity);
        Assert.Equal(100m, p.AverageCost);
        Assert.Equal(20m, s.Dividends);
        Assert.Equal(3m, s.Fees);
        Assert.Equal(-1000 + 598 + 20 - 3m, s.Cash);
    }

    [Fact]
    public void Full_sell_removes_position_and_oversell_throws()
    {
        var closed = PortfolioCalculator.Calculate([
            Tx(1, TransactionType.Buy, "2026-01-02", 1, 5, 10),
            Tx(2, TransactionType.Sell, "2026-01-03", 1, 5, 12),
        ]);
        Assert.Empty(closed.Positions);
        Assert.Throws<OversellException>(() => PortfolioCalculator.Calculate([
            Tx(1, TransactionType.Sell, "2026-01-01", 1, 1, 10),
            Tx(2, TransactionType.Buy, "2026-01-02", 1, 5, 10),
        ]));
    }

    [Fact]
    public void Interest_tax_and_transfers_affect_cash_but_not_positions()
    {
        var s = PortfolioCalculator.Calculate([
            Tx(1, TransactionType.Deposit, "2026-01-01", amount: 1000),
            Tx(2, TransactionType.Interest, "2026-01-02", amount: 10),
            Tx(3, TransactionType.Tax, "2026-01-03", amount: 4),
            Tx(4, TransactionType.TransferIn, "2026-01-04", amount: 200),
            Tx(5, TransactionType.TransferOut, "2026-01-05", amount: 50),
        ]);
        Assert.Equal(10m, s.Interest);
        Assert.Equal(4m, s.TaxPaid);
        Assert.Equal(200m, s.TransferIn);
        Assert.Equal(50m, s.TransferOut);
        Assert.Equal(1000 + 10 - 4 + 200 - 50m, s.Cash);
        Assert.Empty(s.Positions);
    }

    [Fact]
    public void Split_multiplies_quantity_and_keeps_cost_basis()
    {
        var s = PortfolioCalculator.Calculate([
            Tx(1, TransactionType.Buy, "2026-01-02", 1, 10, 100),
            Tx(2, TransactionType.Split, "2026-02-01", 1, qty: 2),
        ]);
        var p = Assert.Single(s.Positions);
        Assert.Equal(20, p.Quantity);
        Assert.Equal(1000m, p.CostBasis);
        Assert.Equal(50m, p.AverageCost);
    }
}

