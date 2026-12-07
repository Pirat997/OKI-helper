using Oki.Api.Domain;

namespace Oki.Api.Portfolio;

public record PositionResult(int InstrumentId, decimal Quantity, decimal AverageCost, decimal CostBasis);

public record PortfolioSummary(
    decimal Cash, decimal TotalDeposits, decimal TotalWithdrawals, decimal Dividends, decimal Fees,
    decimal RealizedPnl, IReadOnlyList<PositionResult> Positions);

public class OversellException(string message) : Exception(message);

// Weighted-average cost method. Buy commission is added to cost; sell commission reduces realized P/L.
public static class PortfolioCalculator
{
    public static decimal Gross(Transaction t) => (t.Quantity ?? 0) * (t.Price ?? 0);

    public static PortfolioSummary Calculate(IEnumerable<Transaction> transactions)
    {
        decimal cash = 0, deposits = 0, withdrawals = 0, dividends = 0, fees = 0, realized = 0;
        var holdings = new Dictionary<int, (decimal Qty, decimal Cost)>();

        foreach (var t in transactions.OrderBy(x => x.Date).ThenBy(x => x.Id))
        {
            switch (t.Type)
            {
                case TransactionType.Deposit: cash += t.Amount; deposits += t.Amount; break;
                case TransactionType.Withdrawal: cash -= t.Amount; withdrawals += t.Amount; break;
                case TransactionType.Dividend: cash += t.Amount; dividends += t.Amount; break;
                case TransactionType.Fee: cash -= t.Amount; fees += t.Amount; break;
                case TransactionType.Buy:
                {
                    var id = t.InstrumentId!.Value;
                    var h = holdings.GetValueOrDefault(id);
                    var cost = Gross(t) + t.Commission;
                    holdings[id] = (h.Qty + t.Quantity!.Value, h.Cost + cost);
                    cash -= cost;
                    break;
                }
                case TransactionType.Sell:
                {
                    var id = t.InstrumentId!.Value;
                    var h = holdings.GetValueOrDefault(id);
                    var qty = t.Quantity!.Value;
                    if (qty > h.Qty)
                        throw new OversellException($"Cannot sell {qty}; only {h.Qty} held on {t.Date:yyyy-MM-dd}.");
                    var avg = h.Qty == 0 ? 0 : h.Cost / h.Qty;
                    var proceeds = Gross(t) - t.Commission;
                    realized += proceeds - avg * qty;
                    holdings[id] = (h.Qty - qty, h.Qty - qty == 0 ? 0 : h.Cost - avg * qty);
                    cash += proceeds;
                    break;
                }
            }
        }

        var positions = holdings.Where(h => h.Value.Qty > 0)
            .Select(h => new PositionResult(h.Key, h.Value.Qty, h.Value.Cost / h.Value.Qty, h.Value.Cost))
            .OrderBy(p => p.InstrumentId).ToList();
        return new PortfolioSummary(cash, deposits, withdrawals, dividends, fees, realized, positions);
    }
}
