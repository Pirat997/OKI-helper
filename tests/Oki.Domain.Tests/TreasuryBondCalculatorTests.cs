namespace Oki.Domain.Tests;

public class TreasuryBondCalculatorTests
{
    private static readonly DateOnly Purchase = new(2024, 1, 31);

    private static BondTerms Terms(TreasuryBondSeries series) =>
        new(series, Purchase, Quantity: 3, FirstRatePercent: 6m, MarginPercent: 1m,
            IndexRatePercent: 1m, FeePerBond: 0.50m);

    [Fact]
    public void Validation_accepts_deflation_and_rejects_invalid_inputs_individually()
    {
        var terms = Terms(TreasuryBondSeries.COI) with { IndexRatePercent = -2m };
        Dictionary<string, string[]> valid = TreasuryBondCalculator.Validate(terms);
        Assert.Empty(valid);

        AssertInvalid(terms with { Series = (TreasuryBondSeries)int.MaxValue });
        AssertInvalid(terms with { Quantity = 0 });
        AssertInvalid(terms with { Quantity = -1 });
        AssertInvalid(terms with { Quantity = int.MaxValue });
        AssertInvalid(terms with { PurchaseDate = DateOnly.MinValue });
        AssertInvalid(terms with { PurchaseDate = DateOnly.MaxValue });
        AssertInvalid(terms with { FirstRatePercent = -1m });
        AssertInvalid(terms with { FirstRatePercent = decimal.MaxValue });
        AssertInvalid(terms with { MarginPercent = decimal.MaxValue });
        AssertInvalid(terms with { IndexRatePercent = decimal.MaxValue });
        AssertInvalid(terms with { FeePerBond = -1m });
        Assert.Throws<ArgumentException>(() => TreasuryBondCalculator.Calculate(
            terms with { PurchaseDate = DateOnly.MaxValue }, Purchase));
    }

    private static void AssertInvalid(BondTerms terms)
    {
        var errors = TreasuryBondCalculator.Validate(terms);
        Assert.Contains(errors.Values.SelectMany(messages => messages),
            message => !string.IsNullOrWhiteSpace(message));
    }

    [Fact]
    public void Coi_calendar_spans_full_life_even_before_purchase_and_floors_cpi_before_margin()
    {
        var terms = Terms(TreasuryBondSeries.COI) with { IndexRatePercent = -2m };
        var asOf = Purchase.AddDays(-1);
        BondValuation before = TreasuryBondCalculator.Calculate(terms, asOf);

        Assert.Equal(asOf, before.AsOf);
        Assert.Equal(0m, before.CurrentValue);
        Assert.Equal(0m, before.PaidCoupons);
        Assert.Equal(0m, before.EarlyRedemptionValue);
        Assert.Equal(Purchase.AddYears(4), before.MaturityDate);
        Assert.Equal(new[]
        {
            (Purchase.AddYears(1), "Coupon", 18m),
            (Purchase.AddYears(2), "Coupon", 3m),
            (Purchase.AddYears(3), "Coupon", 3m),
            (Purchase.AddYears(4), "Maturity", 303m)
        }, before.Calendar.Select(e => (e.Date, e.Kind, e.Amount)));

        var bought = TreasuryBondCalculator.Calculate(terms, Purchase);
        Assert.Equal(300m, bought.Principal);
        Assert.Equal(300m, bought.CurrentValue);
        Assert.Equal(0m, bought.PaidCoupons);

        var firstCoupon = TreasuryBondCalculator.Calculate(terms, Purchase.AddYears(1));
        Assert.Equal(300m, firstCoupon.CurrentValue);
        Assert.Equal(18m, firstCoupon.PaidCoupons);

        foreach (var date in new[] { before.MaturityDate, before.MaturityDate.AddYears(1) })
        {
            var value = TreasuryBondCalculator.Calculate(terms, date);
            Assert.Equal(303m, value.CurrentValue);
            Assert.Equal(24m, value.PaidCoupons);
            Assert.Equal(303m, value.EarlyRedemptionValue);
        }
    }

    [Fact]
    public void Edo_capitalizes_annually_at_the_reset_rate_and_charges_the_fee_per_bond()
    {
        var terms = Terms(TreasuryBondSeries.EDO);
        var yearTwo = TreasuryBondCalculator.Calculate(terms, Purchase.AddYears(2));

        // Each bond grows to 106 in year one and 108.12 in year two.
        Assert.Equal(324.36m, yearTwo.CurrentValue);
        Assert.Equal(322.86m, yearTwo.EarlyRedemptionValue);
        Assert.Equal(0m, yearTwo.PaidCoupons);
        Assert.Equal(Purchase.AddYears(10), yearTwo.MaturityDate);
        var payment = Assert.Single(yearTwo.Calendar);
        Assert.Equal((Purchase.AddYears(10), "Maturity", 380.04m),
            (payment.Date, payment.Kind, payment.Amount));
        Assert.Equal(payment.Amount,
            TreasuryBondCalculator.Calculate(terms, yearTwo.MaturityDate).CurrentValue);
    }

    [Theory]
    [InlineData(TreasuryBondSeries.ROR, 12)]
    [InlineData(TreasuryBondSeries.DOR, 24)]
    public void Monthly_coupons_reset_after_month_one_and_stay_anchored_to_purchase_day(
        TreasuryBondSeries series, int months)
    {
        var terms = Terms(series) with { FirstRatePercent = 12m, IndexRatePercent = 5m };
        var firstCoupon = TreasuryBondCalculator.Calculate(terms, new DateOnly(2024, 2, 29));
        Assert.Equal(3m, firstCoupon.PaidCoupons);
        Assert.Equal(300m, firstCoupon.CurrentValue);

        // March 15 is 15/31 of the way from Feb 29 to Mar 31.
        // 0.50 per bond for a full reset month accrues to 0.24 per bond.
        var partial = TreasuryBondCalculator.Calculate(terms, new DateOnly(2024, 3, 15));
        Assert.Equal(300.72m, partial.CurrentValue);
        Assert.Equal(3m, partial.PaidCoupons);
        Assert.Equal(Purchase.AddMonths(months), partial.MaturityDate);

        var expected = Enumerable.Range(1, months).Select(i =>
            (Purchase.AddMonths(i), i == months ? "Maturity" : "Coupon",
                i == months ? 301.50m : i == 1 ? 3m : 1.50m));
        Assert.Equal(expected, partial.Calendar.Select(e => (e.Date, e.Kind, e.Amount)));

        var mature = TreasuryBondCalculator.Calculate(terms, partial.MaturityDate);
        Assert.Equal(301.50m, mature.CurrentValue);
        Assert.Equal(3m + (months - 2) * 1.50m, mature.PaidCoupons);
    }

    [Fact]
    public void Half_grosz_coupon_rounds_away_from_zero_before_multiplying_by_quantity()
    {
        var terms = Terms(TreasuryBondSeries.ROR) with { FirstRatePercent = 12.06m };
        var value = TreasuryBondCalculator.Calculate(terms, Purchase.AddMonths(1));

        // 1.005 PLN rounds to 1.01 per bond, not 3.02 for the holding.
        Assert.Equal(3.03m, value.PaidCoupons);
        Assert.Equal(3.03m, value.Calendar.Single(e => e.Date == Purchase.AddMonths(1)).Amount);
    }

    [Fact]
    public void Tos_compounds_the_original_fixed_rate_for_three_years_without_paying_coupons()
    {
        var terms = Terms(TreasuryBondSeries.TOS) with { FirstRatePercent = 10m };
        var mature = TreasuryBondCalculator.Calculate(terms, Purchase.AddYears(3));

        Assert.Equal(Purchase.AddYears(3), mature.MaturityDate);
        Assert.Equal(399.30m, mature.CurrentValue);
        Assert.Equal(0m, mature.PaidCoupons);
        var payment = Assert.Single(mature.Calendar);
        Assert.Equal((mature.MaturityDate, "Maturity", 399.30m),
            (payment.Date, payment.Kind, payment.Amount));
    }

    [Fact]
    public void Ots_accrues_actual_days_over_365_but_pays_interest_only_at_maturity()
    {
        var terms = Terms(TreasuryBondSeries.OTS) with { FirstRatePercent = 10m, FeePerBond = 0m };
        var early = TreasuryBondCalculator.Calculate(terms, Purchase.AddDays(45));
        Assert.Equal(303.69m, early.CurrentValue);
        Assert.Equal(300m, early.EarlyRedemptionValue);
        Assert.Equal(0m, early.PaidCoupons);

        // Jan 31 to Apr 30 is 90 days in 2024: 10 * 90 / 365 rounds to 2.47.
        var maturity = new DateOnly(2024, 4, 30);
        Assert.Equal(maturity, early.MaturityDate);
        var payment = Assert.Single(early.Calendar);
        Assert.Equal((maturity, "Maturity", 307.41m), (payment.Date, payment.Kind, payment.Amount));
        var mature = TreasuryBondCalculator.Calculate(terms, maturity);
        Assert.Equal(307.41m, mature.CurrentValue);
        Assert.Equal(0m, mature.PaidCoupons);
    }
}
