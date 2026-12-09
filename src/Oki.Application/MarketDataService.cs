using Microsoft.EntityFrameworkCore;
using Oki.Application.Quotes;
using Oki.Domain;

namespace Oki.Application;

public record SnapshotDto(DateOnly Date, decimal Value, decimal Cost, decimal Cash, string Currency);
public record RefreshResultDto(int PriceBars, int FxRates, int Snapshots);

public class MarketDataService(IAppDbContext db, ICurrentUser user, IQuoteProvider quotes, IFxProvider fxProvider,
    ValuationService valuation, IClock clock)
{
    // Scheduled refresh: every instrument and every account.
    public Task<RefreshResultDto> RefreshAllAsync(CancellationToken ct = default) => RefreshAsync(null, ct);

    // On-demand refresh: only the caller's instruments and accounts, so one user can't trigger provider calls for the whole catalog.
    public Task<RefreshResultDto> RefreshForCurrentUserAsync(CancellationToken ct = default) => RefreshAsync(user.UserId, ct);

    private async Task<RefreshResultDto> RefreshAsync(string? userId, CancellationToken ct)
    {
        var accounts = await db.Accounts.Where(a => userId == null || a.UserId == userId).ToListAsync(ct);
        var accountIds = accounts.Select(a => a.Id).ToList();

        var instrumentQuery = db.Instruments.AsQueryable();
        if (userId is not null)
        {
            var usedIds = await db.Transactions.Where(t => accountIds.Contains(t.AccountId) && t.InstrumentId != null)
                .Select(t => t.InstrumentId!.Value).Distinct().ToListAsync(ct);
            instrumentQuery = instrumentQuery.Where(i => usedIds.Contains(i.Id));
        }

        var bars = await RefreshPriceBarsAsync(await instrumentQuery.ToListAsync(ct), ct);
        var fx = await RefreshFxAsync(ct);
        var snapshots = await RefreshSnapshotsAsync(accounts, ct);
        return new RefreshResultDto(bars, fx, snapshots);
    }

    private async Task<int> RefreshPriceBarsAsync(IReadOnlyList<Instrument> instruments, CancellationToken ct)
    {
        var added = 0;
        foreach (var instrument in instruments)
        {
            var existing = (await db.PriceBars.Where(p => p.InstrumentId == instrument.Id).Select(p => p.Date).ToListAsync(ct)).ToHashSet();
            // A year of history backfills an instrument without bars; afterwards a month overlaps enough to close gaps.
            var history = await quotes.GetHistoryAsync(
                instrument.ProviderSymbol ?? InstrumentService.DefaultProviderSymbol(instrument.Market, instrument.Symbol),
                existing.Count == 0 ? "1y" : "1m", ct);
            if (history is null) continue;
            foreach (var point in history)
            {
                if (!existing.Add(point.Date)) continue;
                db.PriceBars.Add(new PriceBar
                {
                    InstrumentId = instrument.Id, Date = point.Date, Close = point.Close,
                    AdjClose = point.Close, Currency = instrument.Currency, Source = "Provider",
                });
                added++;
            }
        }
        await db.SaveChangesAsync(ct);
        return added;
    }

    private async Task<int> RefreshFxAsync(CancellationToken ct)
    {
        var today = clock.Today;
        var known = (await db.FxRates.Where(r => r.Date == today).Select(r => r.Currency).ToListAsync(ct)).ToHashSet();
        var added = 0;
        foreach (var rate in await fxProvider.GetRatesAsync(today, ct))
        {
            if (!known.Add(rate.Currency)) continue;
            db.FxRates.Add(new FxRate { Currency = rate.Currency, Date = today, Mid = rate.Mid });
            added++;
        }
        await db.SaveChangesAsync(ct);
        return added;
    }

    private async Task<int> RefreshSnapshotsAsync(IReadOnlyList<InvestmentAccount> accounts, CancellationToken ct)
    {
        var today = clock.Today;
        var added = 0;
        foreach (var account in accounts)
        {
            var v = await valuation.ValueAccountForSnapshotAsync(account, ct);
            var snapshot = await db.PortfolioSnapshots.FirstOrDefaultAsync(s => s.AccountId == account.Id && s.Date == today, ct);
            if (snapshot is null)
            {
                snapshot = new PortfolioSnapshot { AccountId = account.Id, Date = today };
                db.PortfolioSnapshots.Add(snapshot);
                added++;
            }
            snapshot.Value = v.Cash + (v.MarketValue ?? v.CostBasis);
            snapshot.Cost = v.CostBasis;
            snapshot.Cash = v.Cash;
            snapshot.Currency = v.Currency;
        }
        await db.SaveChangesAsync(ct);
        return added;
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
