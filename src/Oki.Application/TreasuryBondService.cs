using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Oki.Domain;

namespace Oki.Application;

public abstract record BondTermsRequest
{
    public required TreasuryBondSeries Series { get; init; }
    public required DateOnly PurchaseDate { get; init; }
    public required int Quantity { get; init; }
    public required decimal FirstRatePercent { get; init; }
    public decimal MarginPercent { get; init; }
    public decimal IndexRatePercent { get; init; }
    public decimal FeePerBond { get; init; }

    internal BondTerms Terms => new(Series, PurchaseDate, Quantity, FirstRatePercent, MarginPercent, IndexRatePercent, FeePerBond);
}

public sealed record BondCalculationRequest(DateOnly? AsOf) : BondTermsRequest;
public sealed record BondHoldingRequest(int AccountId) : BondTermsRequest;
public sealed record BondHoldingDto(int Id, int AccountId, TreasuryBondSeries Series, DateOnly PurchaseDate,
    int Quantity, decimal FirstRatePercent, decimal MarginPercent, decimal IndexRatePercent, decimal FeePerBond,
    BondValuation Valuation);

public class TreasuryBondService(IAppDbContext db, ICurrentUser user, IClock clock)
{
    private IQueryable<TreasuryBondHolding> OwnedHoldings() =>
        from h in db.TreasuryBondHoldings
        join a in db.Accounts on h.AccountId equals a.Id
        where a.UserId == user.UserId && (a.Type == AccountType.IKE || a.Type == AccountType.IKZE)
        select h;

    private static BondHoldingDto ToDto(TreasuryBondHolding h, DateOnly asOf)
    {
        var terms = new BondTerms(h.Series, h.PurchaseDate, h.Quantity, h.FirstRatePercent, h.MarginPercent, h.IndexRatePercent, h.FeePerBond);
        return new(h.Id, h.AccountId, h.Series, h.PurchaseDate, h.Quantity, h.FirstRatePercent, h.MarginPercent,
            h.IndexRatePercent, h.FeePerBond, TreasuryBondCalculator.Calculate(terms, asOf));
    }

    public async Task<Result<BondValuation>> CalculateAsync(BondCalculationRequest request)
    {
        var terms = request.Terms;
        var errors = TreasuryBondCalculator.Validate(terms);
        if (errors.Count > 0) return Result<BondValuation>.Invalid(errors);
        var asOf = request.AsOf ?? clock.Today;
        var valuation = TreasuryBondCalculator.Calculate(terms, asOf);
        db.CalculationRuns.Add(new CalculationRun
        {
            Type = "TreasuryBond", UserId = user.UserId, CreatedAt = clock.UtcNow,
            EngineVersion = "bond-v1", InputJson = JsonSerializer.Serialize(new { terms, asOf }),
            OutputJson = JsonSerializer.Serialize(valuation)
        });
        await db.SaveChangesAsync();
        return Result<BondValuation>.Ok(valuation);
    }

    public async Task<IReadOnlyList<BondHoldingDto>> ListAsync(DateOnly? asOf)
    {
        var date = asOf ?? clock.Today;
        var holdings = await OwnedHoldings().AsNoTracking().OrderBy(h => h.Id).ToListAsync();
        return holdings.Select(h => ToDto(h, date)).ToList();
    }

    public async Task<Result<BondHoldingDto>> GetAsync(int id, DateOnly? asOf)
    {
        var h = await OwnedHoldings().AsNoTracking().FirstOrDefaultAsync(h => h.Id == id);
        return h is null ? Result<BondHoldingDto>.NotFound() : Result<BondHoldingDto>.Ok(ToDto(h, asOf ?? clock.Today));
    }

    public async Task<Result<BondHoldingDto>> SaveAsync(int? id, BondHoldingRequest request)
    {
        var h = id.HasValue ? await OwnedHoldings().FirstOrDefaultAsync(h => h.Id == id) : new TreasuryBondHolding();
        if (h is null) return Result<BondHoldingDto>.NotFound();

        var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == request.AccountId && a.UserId == user.UserId);
        if (account is null) return Result<BondHoldingDto>.NotFound();
        if (account.Type is not (AccountType.IKE or AccountType.IKZE))
            return Result<BondHoldingDto>.Invalid(new() { ["accountId"] = ["Select an IKE or IKZE account."] });
        var errors = TreasuryBondCalculator.Validate(request.Terms);
        if (request.PurchaseDate > clock.Today)
            errors["purchaseDate"] = ["A registered purchase cannot be in the future. Use the calculator for a projection."];
        if (errors.Count > 0) return Result<BondHoldingDto>.Invalid(errors);

        h.AccountId = request.AccountId;
        h.Series = request.Series;
        h.PurchaseDate = request.PurchaseDate;
        h.Quantity = request.Quantity;
        h.FirstRatePercent = request.FirstRatePercent;
        h.IndexRatePercent = request.IndexRatePercent;
        h.MarginPercent = request.MarginPercent;
        h.FeePerBond = request.FeePerBond;
        if (!id.HasValue) db.TreasuryBondHoldings.Add(h);
        await db.SaveChangesAsync();
        return Result<BondHoldingDto>.Ok(ToDto(h, clock.Today));
    }

    public async Task<Result<None>> DeleteAsync(int id)
    {
        var h = await OwnedHoldings().FirstOrDefaultAsync(h => h.Id == id);
        if (h is null) return Result<None>.NotFound();
        db.TreasuryBondHoldings.Remove(h);
        await db.SaveChangesAsync();
        return Result<None>.Ok(default);
    }
}
