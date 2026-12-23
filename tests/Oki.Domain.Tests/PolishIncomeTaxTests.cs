namespace Oki.Domain.Tests;

public class PolishIncomeTaxTests
{
    private static TaxYearConfig Rules => TaxYearConfig.SeedData()[0];

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(30_000, 0)]
    [InlineData(40_000, 1_200)]
    [InlineData(120_000, 10_800)]
    [InlineData(130_000, 14_000)]
    public void Pit_uses_allowance_and_both_brackets(int taxable, int expected) =>
        Assert.Equal(expected, PolishIncomeTax.Pit(taxable, Rules));

    [Fact]
    public void Employment_deducts_employee_social_contributions_and_kup_not_health()
    {
        Assert.Equal(121_257.60m, PolishIncomeTax.EmploymentTaxableIncome(144_000m, 30, true, Rules));
        Assert.Equal(257_829.24m, PolishIncomeTax.EmploymentTaxableIncome(300_000m, 30, true, Rules));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(85_528)]
    [InlineData(85_529)]
    public void Youth_relief_and_kup_do_not_create_negative_taxable_income(int gross) =>
        Assert.Equal(0m, PolishIncomeTax.EmploymentTaxableIncome(gross, 25, true, Rules));

    [Fact]
    public void Youth_relief_applies_only_when_enabled_and_under_26()
    {
        Assert.Equal(9_487.8888m, PolishIncomeTax.EmploymentTaxableIncome(100_000m, 25, true, Rules));
        Assert.Equal(83_290m, PolishIncomeTax.EmploymentTaxableIncome(100_000m, 26, true, Rules));
        Assert.Equal(83_290m, PolishIncomeTax.EmploymentTaxableIncome(100_000m, 25, false, Rules));
    }

    [Fact]
    public void Youth_relief_prorates_even_capped_social_contributions_and_allows_standard_kup()
    {
        var config = new TaxYearConfig
        {
            ZusAnnualCap = 100_000m,
            ZusPensionDisabilityRate = 0.10m,
            ZusSicknessRate = 0.05m,
            YoungReliefLimit = 50_000m,
            EmploymentKup = 4_000m
        };
        // 150,000 taxable revenue less 75% of the 20,000 paid in social contributions and 4,000 KUP.
        Assert.Equal(131_000m, PolishIncomeTax.EmploymentTaxableIncome(200_000m, 25, true, config));
    }

    [Theory]
    [InlineData(30_000, 2_000, 0)]
    [InlineData(31_000, 2_000, 120)]
    [InlineData(120_000, 2_000, 240)]
    [InlineData(121_000, 2_000, 440)]
    [InlineData(130_000, 2_000, 640)]
    [InlineData(130_000, 0, 0)]
    public void Scale_refund_is_the_actual_drop_in_pit(int taxable, int contribution, int expected) =>
        Assert.Equal(expected, PolishIncomeTax.MarginalRefund(taxable, contribution, false, Rules));

    [Theory]
    [InlineData(-1, 4_000, 0)]
    [InlineData(2_000, 4_000, 400)]
    [InlineData(20_000, 4_000, 800)]
    [InlineData(20_000, -1, 0)]
    public void Linear_refund_uses_configured_rate_without_an_allowance_and_caps_deduction_at_income(
        int taxable, int contribution, int expected) =>
        Assert.Equal(expected, PolishIncomeTax.MarginalRefund(taxable, contribution, true,
            new TaxYearConfig { PitLinearRate = 0.20m }));
}
