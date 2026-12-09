using Oki.Domain;

namespace Oki.Domain.Portfolio;

public record PositionResult(int InstrumentId, decimal Quantity, decimal AverageCost, decimal CostBasis);

public record PortfolioSummary(
    decimal Cash, decimal TotalDeposits, decimal TotalWithdrawals, decimal Dividends, decimal Fees,
    decimal RealizedPnl, decimal Interest, decimal TaxPaid, decimal TransferIn, decimal TransferOut,
    IReadOnlyList<PositionResult> Positions);

public class OversellException(string message) : Exception(message);

// Weighted-average cost method. Buy commission is added to cost; sell commission reduces realized P/L.
// All amounts are taken at face value (Transaction.Currency/FxRate are recorded but not converted here yet).
public static class PortfolioCalculator
{
    public static decimal Gross(Transaction t) => (t.Quantity ?? 0) * (t.Price ?? 0);

    public static PortfolioSummary Calculate(IEnumerable<Transaction> transactions)
    {
        decimal cash = 0, deposits = 0, withdrawals = 0, dividends = 0, fees = 0, realized = 0;
        decimal interest = 0, taxPaid = 0, transferIn = 0, transferOut = 0;
        var holdings = new Dictionary<int, (decimal Qty, decimal Cost)>();

        foreach (var t in transactions.OrderBy(x => x.Date).ThenBy(x => x.Id))
        {
            switch (t.Type)
            {
                case TransactionType.Deposit: cash += t.Amount; deposits += t.Amount; break;
                case TransactionType.Withdrawal: cash -= t.Amount; withdrawals += t.Amount; break;
                case TransactionType.Dividend: cash += t.Amount; dividends += t.Amount; break;
                case TransactionType.Fee: cash -= t.Amount; fees += t.Amount; break;
                case TransactionType.Interest: cash += t.Amount; interest += t.Amount; break;
                case TransactionType.Tax: cash -= t.Amount; taxPaid += t.Amount; break;
                case TransactionType.TransferIn: cash += t.Amount; transferIn += t.Amount; break;
                case TransactionType.TransferOut: cash -= t.Amount; transferOut += t.Amount; break;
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
                case TransactionType.Split:
                {
                    var id = t.InstrumentId!.Value;
                    var h = holdings.GetValueOrDefault(id);
                    var ratio = t.Quantity!.Value;
                    holdings[id] = (h.Qty * ratio, h.Cost); // cost basis unchanged, so average cost per share drops
                    break;
                }
            }
        }

        var positions = holdings.Where(h => h.Value.Qty > 0)
            .Select(h => new PositionResult(h.Key, h.Value.Qty, h.Value.Cost / h.Value.Qty, h.Value.Cost))
            .OrderBy(p => p.InstrumentId).ToList();
        return new PortfolioSummary(cash, deposits, withdrawals, dividends, fees, realized, interest, taxPaid, transferIn, transferOut, positions);
    }
}
