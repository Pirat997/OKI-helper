using Microsoft.EntityFrameworkCore;
using Oki.Application.Quotes;
using Oki.Domain;
using Oki.Domain.Portfolio;

namespace Oki.Application;

public record SnapshotDto(DateOnly Date, decimal Value, decimal Cost, decimal Cash, string Currency);
public record RefreshResultDto(int PriceBars, int FxRates, int Snapshots);

public class MarketDataService(IAppDbContext db, ICurrentUser user, IQuoteProvider quotes, IFxProvider fxProvider, IClock clock)
{
    public async Task<RefreshResultDto> RefreshAsync(CancellationToken ct = default)
    {
        var today = clock.Today;
        var priceBars = 0;
        var instruments = await db.Instruments.ToListAsync(ct);
        foreach (var instrument in instruments)
        {
            var providerSymbol = instrument.ProviderSymbol ?? InstrumentService.DefaultProviderSymbol(instrument.Market, instrument.Symbol);
            var history = await quotes.GetHistoryAsync(providerSymbol, "1m", ct);
            if (history is null) continue;
            foreach (var point in history)
            {
                var existing = await db.PriceBars.FirstOrDefaultAsync(p => p.InstrumentId == instrument.Id && p.Date == point.Date, ct);
                if (existing is null)
                {
                    db.PriceBars.Add(new PriceBar
                    {
                        InstrumentId = instrument.Id, Date = point.Date, Close = point.Close,
                        AdjClose = point.Close, Currency = instrument.Currency, Source = "Yahoo/Stooq"
                    });
                    priceBars++;
                }
            }
        }

        var fxRates = 0;
        var rates = await fxProvider.GetRatesAsync(today, ct);
        foreach (var rate in rates)
        {
            if (!await db.FxRates.AnyAsync(r => r.Currency == rate.Currency && r.Date == today, ct))
            {
                db.FxRates.Add(new FxRate { Currency = rate.Currency, Date = today, Mid = rate.Mid });
                fxRates++;
            }
        }

        await db.SaveChangesAsync(ct);

        var snapshotCount = 0;
        var accounts = await db.Accounts.ToListAsync(ct);
        foreach (var account in accounts)
        {
            var txs = await db.Transactions.Where(t => t.AccountId == account.Id).ToListAsync(ct);
            var summary = PortfolioCalculator.Calculate(txs);
            var marketValue = 0m;
            foreach (var position in summary.Positions)
            {
                var instrument = await db.Instruments.FindAsync([position.InstrumentId], ct);
                if (instrument is null) continue;
                var providerSymbol = instrument.ProviderSymbol ?? InstrumentService.DefaultProviderSymbol(instrument.Market, instrument.Symbol);
                var quote = await quotes.GetQuoteAsync(providerSymbol, ct);
                if (quote is not null) marketValue += position.Quantity * quote.Price;
                else marketValue += position.CostBasis;
            }
            var value = summary.Cash + marketValue;
            var cost = summary.Positions.Sum(p => p.CostBasis);
            if (await db.PortfolioSnapshots.AnyAsync(s => s.AccountId == account.Id && s.Date == today, ct)) continue;
            db.PortfolioSnapshots.Add(new PortfolioSnapshot
            {
                AccountId = account.Id, Date = today, Value = value, Cost = cost,
                Cash = summary.Cash, Currency = account.Currency
            });
            snapshotCount++;
        }
        await db.SaveChangesAsync(ct);
        return new RefreshResultDto(priceBars, fxRates, snapshotCount);
    }

    public async Task<Result<IReadOnlyList<SnapshotDto>>> SnapshotsAsync(int accountId, int days, CancellationToken ct = default)
    {
        var a = await db.Accounts.FirstOrDefaultAsync(x => x.Id == accountId && x.UserId == user.UserId, ct);
        if (a is null) return Result<IReadOnlyList<SnapshotDto>>.NotFound();
        var since = clock.Today.AddDays(-Math.Clamp(days, 1, 3650));
        var snapshots = await db.PortfolioSnapshots.Where(s => s.AccountId == accountId && s.Date >= since)
            .OrderBy(s => s.Date)
            .Select(s => new SnapshotDto(s.Date, s.Value, s.Cost, s.Cash, s.Currency))
            .ToListAsync(ct);
        return Result<IReadOnlyList<SnapshotDto>>.Ok(snapshots);
    }
}
