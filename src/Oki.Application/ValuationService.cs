using Microsoft.EntityFrameworkCore;
using Oki.Application.Quotes;
using Oki.Domain;
using Oki.Domain.Portfolio;

namespace Oki.Application;

public record PositionValuation(int InstrumentId, string Symbol, string Name, string Currency, InstrumentType AssetClass, Market Region,
    decimal Quantity, decimal AverageCost, decimal CostBasis, decimal? Price, decimal? MarketValue, decimal? UnrealizedPnl,
    decimal? UnrealizedPnlPercent, decimal? ChangePercent);

public record AccountValuation(int AccountId, AccountType Type, string Name, string Currency, decimal Cash, decimal CostBasis,
    decimal? MarketValue, decimal? UnrealizedPnl, decimal RealizedPnl, double? Xirr, IReadOnlyList<PositionValuation> Positions);

public record AllocationSlice(string Key, decimal Value);

public record DashboardDto(decimal TotalCash, decimal TotalCostBasis, decimal? TotalMarketValue, decimal? TotalUnrealizedPnl,
    decimal TotalRealizedPnl, double? Xirr, IReadOnlyList<AccountValuation> Accounts, IReadOnlyList<AllocationSlice> ByAssetClass,
    IReadOnlyList<AllocationSlice> ByCurrency, IReadOnlyList<AllocationSlice> ByRegion, IReadOnlyList<PositionValuation> TopMovers);

// Valuation is "best effort": amounts are taken at face value across currencies (no FX conversion yet, see AGENTS.md
// known limitations), and XIRR is a money-weighted return from external deposits/withdrawals/transfers to the current
// value; true time-weighted return needs persisted daily snapshots and is deferred to Phase 3.
public class ValuationService(IAppDbContext db, ICurrentUser user, IQuoteProvider quotes, IFxProvider fxProvider, IClock clock)
{
    private async Task<decimal> GetFxAsync(string currency, CancellationToken ct)
    {
        currency = string.IsNullOrWhiteSpace(currency) ? "PLN" : currency.Trim().ToUpperInvariant();
        if (currency == "PLN") return 1m;
        var rate = await db.FxRates.Where(r => r.Currency == currency && r.Date <= clock.Today)
            .OrderByDescending(r => r.Date).Select(r => r.Mid).FirstOrDefaultAsync(ct);
        if (rate > 0) return rate;
        var rates = await fxProvider.GetRatesAsync(clock.Today, ct);
        var quote = rates.FirstOrDefault(r => r.Currency.Equals(currency, StringComparison.OrdinalIgnoreCase));
        if (quote is null) return 1m;
        if (!await db.FxRates.AnyAsync(r => r.Currency == currency && r.Date == clock.Today, ct))
        {
            db.FxRates.Add(new FxRate { Currency = currency, Date = clock.Today, Mid = quote.Mid });
            await db.SaveChangesAsync(ct);
        }
        return quote.Mid;
    }

    private static bool IsExternalFlow(TransactionType t) =>
        t is TransactionType.Deposit or TransactionType.Withdrawal or TransactionType.TransferIn or TransactionType.TransferOut;

    private static decimal FlowSign(TransactionType t) => t is TransactionType.Deposit or TransactionType.TransferIn ? -1 : 1;

    private async Task<IReadOnlyList<PositionValuation>> ValuePositionsAsync(PortfolioSummary s, CancellationToken ct)
    {
        var ids = s.Positions.Select(p => p.InstrumentId).ToList();
        var instruments = await db.Instruments.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        var quoteBySymbol = new Dictionary<string, Quote?>();
        var result = new List<PositionValuation>();
        foreach (var p in s.Positions)
        {
            var i = instruments[p.InstrumentId];
            var providerSymbol = i.ProviderSymbol ?? InstrumentService.DefaultProviderSymbol(i.Market, i.Symbol);
            if (!quoteBySymbol.TryGetValue(providerSymbol, out var q))
            {
                q = await quotes.GetQuoteAsync(providerSymbol, ct);
                quoteBySymbol[providerSymbol] = q;
            }
            var fx = await GetFxAsync(i.Currency, ct);
            var costBasisPln = p.CostBasis * await GetFxAsync(i.Currency, ct);
            var averageCostPln = p.AverageCost * await GetFxAsync(i.Currency, ct);
            var marketValue = q is not null ? p.Quantity * q.Price * fx : (decimal?)null;
            var unrealized = marketValue is not null ? marketValue - costBasisPln : null;
            var unrealizedPct = unrealized is not null && costBasisPln != 0 ? unrealized / costBasisPln * 100 : null;
            result.Add(new PositionValuation(p.InstrumentId, i.Symbol, i.Name, i.Currency, i.Type, i.Market,
                p.Quantity, averageCostPln, costBasisPln, q?.Price, marketValue, unrealized, unrealizedPct, q?.ChangePercent));
        }
        return result;
    }

    private async Task<decimal> ConvertCashAsync(IReadOnlyList<Transaction> transactions, decimal fallbackCash, CancellationToken ct)
    {
        if (transactions.Count == 0) return fallbackCash;
        decimal total = 0;
        foreach (var t in transactions)
        {
            var currency = string.IsNullOrWhiteSpace(t.Currency) ? "PLN" : t.Currency;
            var fx = t.FxRate != 1m ? t.FxRate : await GetFxAsync(currency, ct);
            var signed = t.Type switch
            {
                TransactionType.Deposit or TransactionType.TransferIn or TransactionType.Dividend or TransactionType.Interest => t.Amount,
                TransactionType.Withdrawal or TransactionType.TransferOut or TransactionType.Fee or TransactionType.Tax => -t.Amount,
                TransactionType.Buy => -t.Amount,
                TransactionType.Sell => t.Amount,
                _ => 0
            };
            total += signed * fx;
        }
        return total;
    }

    private static double? Xirr(IReadOnlyList<Transaction> transactions, decimal terminalValue, DateOnly asOf)
    {
        var flows = transactions.Where(t => IsExternalFlow(t.Type))
            .Select(t => new CashFlow(t.Date, FlowSign(t.Type) * t.Amount)).ToList();
        flows.Add(new CashFlow(asOf, terminalValue));
        return XirrCalculator.Calculate(flows);
    }

    public async Task<Result<AccountValuation>> AccountAsync(int accountId, CancellationToken ct)
    {
        var a = await db.Accounts.FirstOrDefaultAsync(x => x.Id == accountId && x.UserId == user.UserId, ct);
        if (a is null) return Result<AccountValuation>.NotFound();
        var txs = await db.Transactions.Where(x => x.AccountId == accountId).ToListAsync(ct);
        var s = PortfolioCalculator.Calculate(txs);
        var positions = await ValuePositionsAsync(s, ct);
        var marketValue = positions.Count == 0 ? 0m : positions.All(p => p.MarketValue is not null) ? positions.Sum(p => p.MarketValue!.Value) : (decimal?)null;
        var costBasis = positions.Sum(p => p.CostBasis);
        var unrealized = marketValue is not null ? marketValue - costBasis : null;
        var cash = await ConvertCashAsync(txs, s.Cash, ct);
        var terminal = cash + (marketValue ?? costBasis);
        var xirr = Xirr(txs, terminal, clock.Today);
        return Result<AccountValuation>.Ok(new AccountValuation(a.Id, a.Type, a.Name, a.Currency, cash,
            costBasis, marketValue, unrealized, s.RealizedPnl, xirr, positions));
    }

    public async Task<DashboardDto> DashboardAsync(CancellationToken ct)
    {
        var accounts = await db.Accounts.Where(a => a.UserId == user.UserId).OrderBy(a => a.Type).ToListAsync(ct);
        var allTxs = await db.Transactions.Where(t => accounts.Select(a => a.Id).Contains(t.AccountId)).ToListAsync(ct);
        var valuations = new List<AccountValuation>();
        var allPositions = new List<PositionValuation>();
        var allFlows = new List<CashFlow>();

        foreach (var a in accounts)
        {
            var txs = allTxs.Where(t => t.AccountId == a.Id).ToList();
            var s = PortfolioCalculator.Calculate(txs);
            var positions = await ValuePositionsAsync(s, ct);
            allPositions.AddRange(positions);
            var marketValue = positions.Count == 0 ? 0m : positions.All(p => p.MarketValue is not null) ? positions.Sum(p => p.MarketValue!.Value) : (decimal?)null;
            var costBasis = positions.Sum(p => p.CostBasis);
            var unrealized = marketValue is not null ? marketValue - costBasis : null;
            var cash = await ConvertCashAsync(txs, s.Cash, ct);
            var terminal = cash + (marketValue ?? costBasis);
            var xirr = Xirr(txs, terminal, clock.Today);
            allFlows.AddRange(txs.Where(t => IsExternalFlow(t.Type)).Select(t => new CashFlow(t.Date, FlowSign(t.Type) * t.Amount)));
            valuations.Add(new AccountValuation(a.Id, a.Type, a.Name, a.Currency, cash, costBasis,
                marketValue, unrealized, s.RealizedPnl, xirr, positions));
        }

        var totalCash = valuations.Sum(v => v.Cash);
        var totalCostBasis = valuations.Sum(v => v.CostBasis);
        var totalMarketValue = valuations.All(v => v.MarketValue is not null) ? valuations.Sum(v => v.MarketValue!.Value) : (decimal?)null;
        var totalUnrealized = totalMarketValue is not null ? totalMarketValue - totalCostBasis : null;
        var totalRealized = valuations.Sum(v => v.RealizedPnl);
        allFlows.Add(new CashFlow(clock.Today, totalCash + (totalMarketValue ?? totalCostBasis)));
        var totalXirr = XirrCalculator.Calculate(allFlows);

        decimal SliceValue(PositionValuation p) => p.MarketValue ?? p.CostBasis;
        var byAssetClass = allPositions.GroupBy(p => p.AssetClass.ToString())
            .Select(g => new AllocationSlice(g.Key, g.Sum(SliceValue))).OrderByDescending(x => x.Value).ToList();
        var byCurrency = allPositions.GroupBy(p => p.Currency)
            .Select(g => new AllocationSlice(g.Key, g.Sum(SliceValue))).OrderByDescending(x => x.Value).ToList();
        var byRegion = allPositions.GroupBy(p => p.Region.ToString())
            .Select(g => new AllocationSlice(g.Key, g.Sum(SliceValue))).OrderByDescending(x => x.Value).ToList();
        var topMovers = allPositions.Where(p => p.ChangePercent is not null)
            .OrderByDescending(p => Math.Abs(p.ChangePercent!.Value)).Take(5).ToList();

        return new DashboardDto(totalCash, totalCostBasis, totalMarketValue, totalUnrealized, totalRealized, totalXirr,
            valuations, byAssetClass, byCurrency, byRegion, topMovers);
    }
}
