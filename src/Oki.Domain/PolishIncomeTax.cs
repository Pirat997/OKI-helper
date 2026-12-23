namespace Oki.Domain;

public static class PolishIncomeTax
{
    public static decimal Pit(decimal taxable, TaxYearConfig config) =>
        Math.Max(0, Math.Min(taxable, config.PitThreshold) - config.PitAllowance) * config.PitLowerRate
        + Math.Max(0, taxable - config.PitThreshold) * config.PitUpperRate;

    public static decimal EmploymentTaxableIncome(decimal annualGross, int age, bool youngRelief, TaxYearConfig config)
    {
        if (annualGross <= 0) return 0;

        // Annual model: age determines eligibility for the whole simulated year, not individual pay dates.
        var exempt = youngRelief && age < 26 ? Math.Min(annualGross, config.YoungReliefLimit) : 0m;
        var taxableRevenue = annualGross - exempt;
        if (taxableRevenue == 0) return 0;

        var social = Math.Min(annualGross, config.ZusAnnualCap) * config.ZusPensionDisabilityRate
            + annualGross * config.ZusSicknessRate;
        // Without pay-date data, allocate annual social contributions pro rata. The exempt share is not deductible.
        var deductibleSocial = social * (taxableRevenue / annualGross);
        var kup = Math.Min(config.EmploymentKup, taxableRevenue);
        return Math.Max(0, taxableRevenue - deductibleSocial - kup);
    }

    public static decimal MarginalRefund(decimal taxable, decimal contribution, bool linear, TaxYearConfig config)
    {
        if (taxable <= 0 || contribution <= 0) return 0;

        var deduction = Math.Min(taxable, contribution);
        return linear
            ? deduction * config.PitLinearRate
            : Pit(taxable, config) - Pit(taxable - deduction, config);
    }
}
