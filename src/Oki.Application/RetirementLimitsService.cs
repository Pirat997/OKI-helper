using Microsoft.EntityFrameworkCore;
using Oki.Domain;

namespace Oki.Application;

public record ContributionYear(int AccountId, string AccountName, AccountType AccountType, int Year,
    decimal Contributed, decimal? Limit);

public class RetirementLimitsService(IAppDbContext db, ICurrentUser user)
{
    public Task<List<TaxYearConfig>> TaxYearsAsync(CancellationToken ct) =>
        db.TaxYearConfigs.AsNoTracking().OrderByDescending(c => c.Year).ToListAsync(ct);

    public async Task<Result<TaxYearConfig>> SaveYearAsync(int year, SaveTaxYearRequest request, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (year != request.Year || year is < 1 or > 9999)
            errors["year"] = ["Provide a valid year matching the route."];

        var current = errors.Count == 0 ? await db.TaxYearConfigs.FindAsync([year], ct) : null;
        var fallback = current ?? new TaxYearConfig();
        var config = new TaxYearConfig
        {
            Year = request.Year,
            IkeLimit = request.IkeLimit,
            IkzeLimit = request.IkzeLimit,
            IkzeSelfEmployedLimit = request.IkzeSelfEmployedLimit,
            OkiLimit = request.OkiLimit,
            PitAllowance = request.PitAllowance,
            PitThreshold = request.PitThreshold,
            PitLowerRate = request.PitLowerRate,
            PitUpperRate = request.PitUpperRate,
            BelkaRate = request.BelkaRate,
            IkzeExitRate = request.IkzeExitRate,
            OkiTaxRate = request.OkiTaxRate,
            PitLinearRate = request.PitLinearRate ?? fallback.PitLinearRate,
            ZusPensionDisabilityRate = request.ZusPensionDisabilityRate ?? fallback.ZusPensionDisabilityRate,
            ZusSicknessRate = request.ZusSicknessRate ?? fallback.ZusSicknessRate,
            ZusAnnualCap = request.ZusAnnualCap ?? fallback.ZusAnnualCap,
            EmploymentKup = request.EmploymentKup ?? fallback.EmploymentKup,
            YoungReliefLimit = request.YoungReliefLimit ?? fallback.YoungReliefLimit
        };

        if (config.IkeLimit < 0 || config.IkzeLimit < 0 || config.IkzeSelfEmployedLimit < config.IkzeLimit || config.OkiLimit < 0)
            errors["limits"] = ["Limits must be non-negative and the self-employed IKZE limit cannot be lower than the standard limit."];
        if (config.PitAllowance < 0 || config.PitThreshold <= 0 || config.PitThreshold < config.PitAllowance)
            errors["pitThreshold"] = ["Provide a positive threshold at or above the non-negative allowance."];
        if (config.PitLowerRate is < 0 or > 1 || config.PitUpperRate is < 0 or > 1 || config.PitUpperRate < config.PitLowerRate
            || config.PitLinearRate is < 0 or > 1 || config.BelkaRate is < 0 or > 1 || config.IkzeExitRate is < 0 or > 1 || config.OkiTaxRate is < 0 or > 1)
            errors["rates"] = ["Use fractions from 0 to 1; the upper PIT rate cannot be below the lower rate."];
        if (config.ZusPensionDisabilityRate is < 0 or > 1 || config.ZusSicknessRate is < 0 or > 1
            || config.ZusPensionDisabilityRate + config.ZusSicknessRate > 1)
            errors["zusRates"] = ["Use fractions from 0 to 1 that add up to at most 1."];
        if (config.ZusAnnualCap < 0)
            errors["zusAnnualCap"] = ["Provide a non-negative annual ZUS cap."];
        if (config.EmploymentKup < 0)
            errors["employmentKup"] = ["Provide non-negative employment costs."];
        if (config.YoungReliefLimit < 0)
            errors["youngReliefLimit"] = ["Provide a non-negative youth relief limit."];
        if (errors.Count != 0) return Result<TaxYearConfig>.Invalid(errors);

        if (current is null) db.TaxYearConfigs.Add(config);
        else db.TaxYearConfigs.Entry(current).CurrentValues.SetValues(config);
        await db.SaveChangesAsync(ct);
        return Result<TaxYearConfig>.Ok(config);
    }

    public async Task<List<ContributionYear>> ContributionsAsync(bool selfEmployed, CancellationToken ct)
    {
        var accounts = await db.Accounts.AsNoTracking()
            .Where(a => a.UserId == user.UserId && AccountTypes.OnePerUser.Contains(a.Type))
            .OrderBy(a => a.Id).Select(a => new { a.Id, a.Name, a.Type }).ToListAsync(ct);
        if (accounts.Count == 0) return [];
        var ids = accounts.Select(a => a.Id).ToArray();
        // Correct a mistaken deposit by editing/deleting it. Withdrawals and transfers do not restore quota.
        var totals = await db.Transactions.Where(t => ids.Contains(t.AccountId) && t.Type == TransactionType.Deposit)
            .GroupBy(t => new { t.AccountId, t.Date.Year })
            .Select(g => new { g.Key.AccountId, g.Key.Year, Total = g.Sum(t => t.Currency == "PLN" ? t.Amount : t.Amount * t.FxRate) })
            .ToDictionaryAsync(r => (r.AccountId, r.Year), r => r.Total, ct);
        var configs = (await TaxYearsAsync(ct)).ToDictionary(c => c.Year);
        var rows = new List<ContributionYear>();
        foreach (var a in accounts)
        {
            var years = configs.Keys.Union(totals.Keys.Where(k => k.AccountId == a.Id).Select(k => k.Year));
            foreach (var year in years.OrderDescending())
            {
                configs.TryGetValue(year, out var config);
                decimal? limit = a.Type switch
                {
                    AccountType.IKE => config?.IkeLimit,
                    AccountType.IKZE => selfEmployed ? config?.IkzeSelfEmployedLimit : config?.IkzeLimit,
                    AccountType.OKI => config?.OkiLimit,
                    _ => null
                };
                rows.Add(new(a.Id, a.Name, a.Type, year, totals.GetValueOrDefault((a.Id, year)), limit));
            }
        }
        return rows;
    }
}
