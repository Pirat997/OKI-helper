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

// Valuation figures (cash, cost, market value, P/L, XIRR) are expressed in PLN, the base currency; `AccountValuation.Currency`
// therefore reports "PLN". Cash flows use the transaction's own FxRate when it was set (!= 1), otherwise the latest persisted
// NBP rate. Position cost basis and market value use the latest NBP rate, so unrealized P/L excludes historical FX moves.
// Realized P/L is still reported at face value in the instrument currency. XIRR is money-weighted, not a true TWR.
public class ValuationService(IAppDbContext db, ICurrentUser user, IQuoteProvider quotes, IFxProvider fxProvider, IClock clock)
{
    private const string BaseCurrency = "PLN";

    // Latest PLN rate per currency, memoised per valuation call; null when no rate is known at all.
    private async Task<decimal?> RateAsync(string? currency, Dictionary<string, decimal?> cache, CancellationToken ct)
    {
        currency = string.IsNullOrWhiteSpace(currency) ? BaseCurrency : currency.Trim().ToUpperInvariant();
        if (currency == BaseCurrency) return 1m;
        if (cache.TryGetValue(currency, out var cached)) return cached;

        decimal? rate = await db.FxRates.Where(r => r.Currency == currency && r.Date <= clock.Today)
            .OrderByDescending(r => r.Date).Select(r => (decimal?)r.Mid).FirstOrDefaultAsync(ct);
        if (rate is null)
        {
            var fetched = (await fxProvider.GetRatesAsync(clock.Today, ct))
                .FirstOrDefault(r => r.Currency.Equals(currency, StringComparison.OrdinalIgnoreCase));
            if (fetched is not null)
            {
                rate = fetched.Mid;
                db.FxRates.Add(new FxRate { Currency = currency, Date = clock.Today, Mid = fetched.Mid });
                await db.SaveChangesAsync(ct);
            }
        }
        cache[currency] = rate;
        return rate;
    }

    private async Task<decimal> TransactionRateAsync(Transaction t, Dictionary<string, decimal?> cache, CancellationToken ct) =>
        t.FxRate != 1m ? t.FxRate : await RateAsync(t.Currency, cache, ct) ?? 1m;

    private static bool IsExternalFlow(TransactionType t) =>
        t is TransactionType.Deposit or TransactionType.Withdrawal or TransactionType.TransferIn or TransactionType.TransferOut;

    private static decimal FlowSign(TransactionType t) => t is TransactionType.Deposit or TransactionType.TransferIn ? -1 : 1;

    // Cash effect of a transaction in its own currency; mirrors PortfolioCalculator (buy cost and sell proceeds include commission).
    private static decimal CashEffect(Transaction t) => t.Type switch
    {
        TransactionType.Deposit or TransactionType.TransferIn or TransactionType.Dividend or TransactionType.Interest => t.Amount,
        TransactionType.Withdrawal or TransactionType.TransferOut or TransactionType.Fee or TransactionType.Tax => -t.Amount,
        TransactionType.Buy => -(t.Amount + t.Commission),
        TransactionType.Sell => t.Amount - t.Commission,
        _ => 0m,
    };

    private async Task<IReadOnlyList<PositionValuation>> ValuePositionsAsync(PortfolioSummary s, Dictionary<string, decimal?> rates, CancellationToken ct)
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
            // Without any known rate the position stays at face value and gets no market value rather than a wrong one.
            var fx = await RateAsync(i.Currency, rates, ct);
            var costBasis = p.CostBasis * (fx ?? 1m);
            var averageCost = p.AverageCost * (fx ?? 1m);
            var marketValue = q is not null && fx is not null ? p.Quantity * q.Price * fx : null;
            var unrealized = marketValue is not null ? marketValue - costBasis : null;
            var unrealizedPct = unrealized is not null && costBasis != 0 ? unrealized / costBasis * 100 : null;
            result.Add(new PositionValuation(p.InstrumentId, i.Symbol, i.Name, i.Currency, i.Type, i.Market,
                p.Quantity, averageCost, costBasis, q?.Price, marketValue, unrealized, unrealizedPct, q?.ChangePercent));
        }
        return result;
    }

    private async Task<(AccountValuation Valuation, List<CashFlow> Flows)> ValueAccountAsync(
        InvestmentAccount a, IReadOnlyList<Transaction> txs, Dictionary<string, decimal?> rates, CancellationToken ct)
    {
        var s = PortfolioCalculator.Calculate(txs);
        var positions = await ValuePositionsAsync(s, rates, ct);
        var marketValue = positions.Count == 0 ? 0m : positions.All(p => p.MarketValue is not null) ? positions.Sum(p => p.MarketValue!.Value) : (decimal?)null;
        var costBasis = positions.Sum(p => p.CostBasis);
        var unrealized = marketValue is not null ? marketValue - costBasis : null;

        decimal cash = 0;
        var flows = new List<CashFlow>();
        foreach (var t in txs)
        {
            var rate = await TransactionRateAsync(t, rates, ct);
            cash += CashEffect(t) * rate;
            if (IsExternalFlow(t.Type)) flows.Add(new CashFlow(t.Date, FlowSign(t.Type) * t.Amount * rate));
        }

        var terminal = cash + (marketValue ?? costBasis);
        var xirrFlows = new List<CashFlow>(flows) { new(clock.Today, terminal) };
        var valuation = new AccountValuation(a.Id, a.Type, a.Name, BaseCurrency, cash, costBasis, marketValue, unrealized,
            s.RealizedPnl, XirrCalculator.Calculate(xirrFlows), positions);
        return (valuation, flows);
    }

    // Not scoped to the current user: used by the background refresh to snapshot every account.
    public async Task<AccountValuation> ValueAccountForSnapshotAsync(InvestmentAccount account, CancellationToken ct)
    {
        var txs = await db.Transactions.Where(t => t.AccountId == account.Id).ToListAsync(ct);
        return (await ValueAccountAsync(account, txs, [], ct)).Valuation;
    }

    public async Task<Result<AccountValuation>> AccountAsync(int accountId, CancellationToken ct)
    {
        var a = await db.Accounts.FirstOrDefaultAsync(x => x.Id == accountId && x.UserId == user.UserId, ct);
        if (a is null) return Result<AccountValuation>.NotFound();
        var txs = await db.Transactions.Where(x => x.AccountId == accountId).ToListAsync(ct);
        return Result<AccountValuation>.Ok((await ValueAccountAsync(a, txs, [], ct)).Valuation);
    }

    public async Task<DashboardDto> DashboardAsync(CancellationToken ct)
    {
        var accounts = await db.Accounts.Where(a => a.UserId == user.UserId).OrderBy(a => a.Type).ToListAsync(ct);
        var accountIds = accounts.Select(a => a.Id).ToList();
        var allTxs = await db.Transactions.Where(t => accountIds.Contains(t.AccountId)).ToListAsync(ct);
        var rates = new Dictionary<string, decimal?>();
        var valuations = new List<AccountValuation>();
        var allPositions = new List<PositionValuation>();
        var allFlows = new List<CashFlow>();

        foreach (var a in accounts)
        {
            var (v, flows) = await ValueAccountAsync(a, allTxs.Where(t => t.AccountId == a.Id).ToList(), rates, ct);
            valuations.Add(v);
            allPositions.AddRange(v.Positions);
            allFlows.AddRange(flows);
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
