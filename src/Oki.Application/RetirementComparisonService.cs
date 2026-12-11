using Microsoft.EntityFrameworkCore;
using Oki.Domain;

namespace Oki.Application;

public record RetirementCompareRequest(int CurrentAge, int RetirementAge, decimal MonthlyGrossSalary,
    decimal MonthlyContribution, decimal ExpectedReturn, string? EmploymentType,
    decimal? IkeYearlyCap = null, decimal? IkzeYearlyCap = null);

/// <summary>Anonymous, stateless comparison: nothing is persisted or logged, and no user context is used.</summary>
public class RetirementComparisonService(IAppDbContext db, IClock clock)
{
    public async Task<Result<ComparisonResult>> CompareAsync(RetirementCompareRequest request, CancellationToken ct)
    {
        var parsed = Enum.TryParse<EmploymentType>(request.EmploymentType, true, out var type)
            && Enum.IsDefined(type) && !int.TryParse(request.EmploymentType, out _);
        var input = new ComparisonInput(request.CurrentAge, request.RetirementAge, request.MonthlyGrossSalary,
            request.MonthlyContribution, request.ExpectedReturn, parsed ? type : (EmploymentType)(-1),
            request.IkeYearlyCap, request.IkzeYearlyCap);

        var year = RetirementComparison.StartYear(clock.Today);
        var config = await db.TaxYearConfigs.AsNoTracking().SingleOrDefaultAsync(c => c.Year == year, ct);
        var errors = RetirementComparison.Validate(input, config);
        if (config is null)
            errors["taxYear"] = [$"No tax configuration for {year}; ask an administrator to add it."];
        if (errors.Count != 0) return Result<ComparisonResult>.Invalid(errors);

        try { return Result<ComparisonResult>.Ok(RetirementComparison.Calculate(input, config!)); }
        catch (ArgumentException e)
        {
            return Result<ComparisonResult>.Invalid(new() { ["comparison"] = [e.Message] });
        }
    }
}
