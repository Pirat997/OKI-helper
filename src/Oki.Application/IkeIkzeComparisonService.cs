using Microsoft.EntityFrameworkCore;
using Oki.Domain;

namespace Oki.Application;

public record IkeIkzeCompareRequest(int CurrentAge, int RetirementAge, string? EmploymentType,
    decimal? MonthlyGrossSalary, decimal? YearlyTaxableIncome, decimal? MonthlyBudget,
    decimal? ExpectedReturn, bool? YoungRelief);

public record PublicTaxYear(int Year, decimal IkeLimit, decimal IkzeLimit, decimal IkzeSelfEmployedLimit,
    decimal? OkiLimit, decimal? OkiTaxRate);

public class IkeIkzeComparisonService(IAppDbContext db, IClock clock)
{
    public async Task<Result<ComparisonResult>> CompareAsync(IkeIkzeCompareRequest request, CancellationToken ct)
    {
        var parsed = Enum.TryParse<EmploymentType>(request.EmploymentType, true, out var type)
            && Enum.GetNames<EmploymentType>().Contains(request.EmploymentType, StringComparer.OrdinalIgnoreCase);
        var input = new ComparisonInput(request.CurrentAge, request.RetirementAge, parsed ? type : (EmploymentType)(-1),
            request.MonthlyGrossSalary, request.YearlyTaxableIncome, request.MonthlyBudget ?? 0,
            request.ExpectedReturn ?? 0, request.YoungRelief);
        var errors = IkeIkzeComparison.Validate(input);
        if (request.ExpectedReturn is null)
            errors["expectedReturn"] = ["Enter an expected annual return."];
        if (errors.Count != 0) return Result<ComparisonResult>.Invalid(errors);

        var year = clock.Today.Year;
        var config = await db.TaxYearConfigs.AsNoTracking().SingleOrDefaultAsync(c => c.Year == year, ct);
        if (config is null)
            return Result<ComparisonResult>.Invalid(new() { ["taxYear"] = [$"No tax configuration for {year}; ask an administrator to add it."] });

        return Result<ComparisonResult>.Ok(IkeIkzeComparison.Calculate(input, config));
    }

    public async Task<Result<PublicTaxYear>> TaxYearAsync(int year, CancellationToken ct)
    {
        var config = await db.TaxYearConfigs.AsNoTracking().SingleOrDefaultAsync(c => c.Year == year, ct);
        return config is null ? Result<PublicTaxYear>.NotFound() : Result<PublicTaxYear>.Ok(
            new(config.Year, config.IkeLimit, config.IkzeLimit, config.IkzeSelfEmployedLimit,
                year >= 2027 ? config.OkiLimit : null, year >= 2027 ? config.OkiTaxRate : null));
    }
}
