using Microsoft.EntityFrameworkCore;
using Oki.Domain;
using Oki.Domain.Portfolio;

namespace Oki.Application;

public record TransactionRequest(TransactionType Type, DateOnly Date, int? InstrumentId, decimal? Quantity, decimal? Price, decimal? Commission, decimal? Amount, string? Note, string? Currency, decimal? FxRate);
public record TransactionDto(int Id, TransactionType Type, DateOnly Date, int? InstrumentId, string? Symbol, decimal? Quantity, decimal? Price, decimal Commission, decimal Amount, string? Note, string Currency, decimal FxRate);
public record TransactionPageDto(IReadOnlyList<TransactionDto> Items, int Total, int Page, int PageSize);
public record PositionDto(int InstrumentId, string Symbol, string Name, string Currency, decimal Quantity, decimal AverageCost, decimal CostBasis);
public record SummaryDto(decimal Cash, decimal TotalDeposits, decimal TotalWithdrawals, decimal Dividends, decimal Fees,
    decimal RealizedPnl, decimal Interest, decimal TaxPaid, decimal TransferIn, decimal TransferOut, IReadOnlyList<PositionDto> Positions);

public class TransactionService(IAppDbContext db, ICurrentUser user)
{
    private static bool IsTrade(TransactionType t) => t is TransactionType.Buy or TransactionType.Sell;
    private static bool IsSplit(TransactionType t) => t == TransactionType.Split;

    private static Dictionary<string, string[]>? Validate(TransactionRequest r, bool instrumentExists)
    {
        var errors = new Dictionary<string, string[]>();
        if (IsTrade(r.Type))
        {
            if (r.InstrumentId is null || !instrumentExists) errors["instrumentId"] = ["A valid instrument is required"];
            if (r.Quantity is null or <= 0) errors["quantity"] = ["Quantity must be greater than 0"];
            if (r.Price is null or < 0) errors["price"] = ["Price must be 0 or more"];
            if (r.Commission is < 0) errors["commission"] = ["Commission can't be negative"];
        }
        else if (IsSplit(r.Type))
        {
            if (r.InstrumentId is null || !instrumentExists) errors["instrumentId"] = ["A valid instrument is required"];
            if (r.Quantity is null or <= 0) errors["quantity"] = ["Split ratio must be greater than 0"];
        }
        else
        {
            if (r.Amount is null or <= 0) errors["amount"] = ["Amount must be greater than 0"];
            if (r.Type == TransactionType.Dividend && (r.InstrumentId is null || !instrumentExists))
                errors["instrumentId"] = ["A valid instrument is required for dividends"];
        }
        return errors.Count > 0 ? errors : null;
    }

    private Task<InvestmentAccount?> OwnAccountAsync(int accountId) =>
        db.Accounts.FirstOrDefaultAsync(a => a.Id == accountId && a.UserId == user.UserId);

    private static TransactionDto ToDto(Transaction t, string? symbol) =>
        new(t.Id, t.Type, t.Date, t.InstrumentId, symbol, t.Quantity, t.Price, t.Commission, t.Amount, t.Note, t.Currency, t.FxRate);

    public async Task<Result<TransactionPageDto>> ListAsync(int accountId, int page = 1, int pageSize = 50,
        TransactionType? type = null, int? instrumentId = null, DateOnly? from = null, DateOnly? to = null)
    {
        if (await OwnAccountAsync(accountId) is null) return Result<TransactionPageDto>.NotFound();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 500);

        var query = from t in db.Transactions
                    where t.AccountId == accountId
                    join i in db.Instruments on t.InstrumentId equals i.Id into ij
                    from i in ij.DefaultIfEmpty()
                    select new { t, Symbol = i != null ? i.Symbol : null };
        if (type is not null) query = query.Where(x => x.t.Type == type);
        if (instrumentId is not null) query = query.Where(x => x.t.InstrumentId == instrumentId);
        if (from is not null) query = query.Where(x => x.t.Date >= from);
        if (to is not null) query = query.Where(x => x.t.Date <= to);

        var total = await query.CountAsync();
        var page_ = await query.OrderByDescending(x => x.t.Date).ThenByDescending(x => x.t.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var items = page_.Select(x => ToDto(x.t, x.Symbol)).ToList();
        return Result<TransactionPageDto>.Ok(new TransactionPageDto(items, total, page, pageSize));
    }

    private async Task<(Dictionary<string, string[]>? Errors, Instrument? Instrument)> ValidateWithInstrumentAsync(TransactionRequest r)
    {
        var instrument = r.InstrumentId is not null ? await db.Instruments.FindAsync(r.InstrumentId) : null;
        var exists = r.InstrumentId is null || instrument is not null;
        return (Validate(r, exists), instrument);
    }

    private static Transaction BuildTransaction(TransactionRequest r, InvestmentAccount account, Instrument? instrument)
    {
        var t = new Transaction
        {
            Type = r.Type, Date = r.Date, Note = r.Note?.Trim(),
            InstrumentId = IsTrade(r.Type) || IsSplit(r.Type) || r.Type == TransactionType.Dividend ? r.InstrumentId : null,
            Quantity = IsTrade(r.Type) || IsSplit(r.Type) ? r.Quantity : null,
            Price = IsTrade(r.Type) ? r.Price : null,
            Commission = IsTrade(r.Type) ? r.Commission ?? 0 : 0,
            Amount = IsTrade(r.Type) || IsSplit(r.Type) ? 0 : r.Amount!.Value,
            Currency = string.IsNullOrWhiteSpace(r.Currency) ? instrument?.Currency ?? account.Currency : r.Currency.Trim().ToUpperInvariant(),
            FxRate = r.FxRate ?? 1m,
        };
        if (IsTrade(t.Type)) t.Amount = PortfolioCalculator.Gross(t);
        return t;
    }

    public async Task<Result<int>> CreateAsync(int accountId, TransactionRequest r)
    {
        var account = await OwnAccountAsync(accountId);
        if (account is null) return Result<int>.NotFound();
        var (err, instrument) = await ValidateWithInstrumentAsync(r);
        if (err is not null) return Result<int>.Invalid(err);

        var t = BuildTransaction(r, account, instrument);
        t.AccountId = accountId;

        var existing = await db.Transactions.Where(x => x.AccountId == accountId).ToListAsync();
        try { PortfolioCalculator.Calculate(existing.Append(t)); }
        catch (OversellException e) { return Result<int>.Conflict(e.Message); }

        db.Transactions.Add(t);
        await db.SaveChangesAsync();
        return Result<int>.Ok(t.Id);
    }

    public async Task<Result<TransactionDto>> UpdateAsync(int accountId, int id, TransactionRequest r)
    {
        var account = await OwnAccountAsync(accountId);
        if (account is null) return Result<TransactionDto>.NotFound();
        var existing = await db.Transactions.Where(x => x.AccountId == accountId).ToListAsync();
        var t = existing.FirstOrDefault(x => x.Id == id);
        if (t is null) return Result<TransactionDto>.NotFound();

        var (err, instrument) = await ValidateWithInstrumentAsync(r);
        if (err is not null) return Result<TransactionDto>.Invalid(err);

        var updated = BuildTransaction(r, account, instrument);
        updated.Id = id;
        updated.AccountId = accountId;

        try { PortfolioCalculator.Calculate(existing.Where(x => x.Id != id).Append(updated)); }
        catch (OversellException e) { return Result<TransactionDto>.Conflict($"Can't save: a later sell would exceed holdings. {e.Message}"); }

        t.Type = updated.Type; t.Date = updated.Date; t.InstrumentId = updated.InstrumentId;
        t.Quantity = updated.Quantity; t.Price = updated.Price; t.Commission = updated.Commission;
        t.Amount = updated.Amount; t.Note = updated.Note; t.Currency = updated.Currency; t.FxRate = updated.FxRate;
        await db.SaveChangesAsync();
        return Result<TransactionDto>.Ok(ToDto(t, instrument?.Symbol));
    }

    public async Task<Result<None>> DeleteAsync(int accountId, int id)
    {
        if (await OwnAccountAsync(accountId) is null) return Result<None>.NotFound();
        var all = await db.Transactions.Where(x => x.AccountId == accountId).ToListAsync();
        var t = all.FirstOrDefault(x => x.Id == id);
        if (t is null) return Result<None>.NotFound();
        try { PortfolioCalculator.Calculate(all.Where(x => x.Id != id)); }
        catch (OversellException e) { return Result<None>.Conflict($"Can't delete: a later sell would exceed holdings. {e.Message}"); }
        db.Transactions.Remove(t);
        await db.SaveChangesAsync();
        return Result<None>.Ok(default);
    }

    public async Task<Result<SummaryDto>> SummaryAsync(int accountId)
    {
        if (await OwnAccountAsync(accountId) is null) return Result<SummaryDto>.NotFound();
        var s = PortfolioCalculator.Calculate(await db.Transactions.Where(x => x.AccountId == accountId).ToListAsync());
        var ids = s.Positions.Select(p => p.InstrumentId).ToList();
        var instruments = await db.Instruments.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var positions = s.Positions.Select(p =>
        {
            var i = instruments[p.InstrumentId];
            return new PositionDto(p.InstrumentId, i.Symbol, i.Name, i.Currency, p.Quantity, p.AverageCost, p.CostBasis);
        }).ToList();
        return Result<SummaryDto>.Ok(new SummaryDto(s.Cash, s.TotalDeposits, s.TotalWithdrawals, s.Dividends, s.Fees,
            s.RealizedPnl, s.Interest, s.TaxPaid, s.TransferIn, s.TransferOut, positions));
    }
}
