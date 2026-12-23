namespace Oki.Domain.Tests;

public class RetirementProjectionTests
{
    private static ProjectionInput Plan => new(Year: 2027, CurrentAge: 40, RetirementAge: 41,
        AnnualContribution: 2_000m, ExpectedReturn: 0.10m, Inflation: 0m,
        ContributionGrowth: 0m, AnnualGrossSalary: 49_000m);

    // Deliberately different from the statutory defaults: all tax math must use the supplied year.
    private static TaxYearConfig Rules(int year = 2027) => new()
    {
        Year = year, IkeLimit = 8_000m, IkzeLimit = 4_000m, IkzeSelfEmployedLimit = 6_000m,
        OkiLimit = 11_000m, PitAllowance = 10_000m, PitThreshold = 50_000m,
        PitLowerRate = 0.10m, PitUpperRate = 0.30m, BelkaRate = 0.20m,
        IkzeExitRate = 0.08m, OkiTaxRate = 0.10m
    };

    private static ProjectionResult Project(RetirementWrapper wrapper, ProjectionInput input) =>
        RetirementProjection.Calculate(wrapper, input, Rules(input.Year));

    [Fact]
    public void Phase_7_linear_refund_remains_uncapped_by_salary()
    {
        var result = Project(RetirementWrapper.IKZE, Plan with { AnnualGrossSalary = 900m, LinearTax = true });
        Assert.Equal(380m, result.FirstYearRefund); // 19% of the full 2,000 contribution.
    }

    [Theory]
    [InlineData(RetirementWrapper.IKE, 15, 2027)]
    [InlineData(RetirementWrapper.IKZE, 15, 2027)]
    [InlineData(RetirementWrapper.OKI, 17, 2027)]
    [InlineData(RetirementWrapper.OKI, 18, 2026)]
    public void Entry_requires_eligibility_at_start_not_at_close(RetirementWrapper wrapper, int age, int year)
    {
        var input = Plan with { Year = year, CurrentAge = age, RetirementAge = age + 1 };
        Assert.ThrowsAny<ArgumentException>(() => Project(wrapper, input));
    }

    [Theory]
    [InlineData(RetirementWrapper.IKE)]
    [InlineData(RetirementWrapper.IKZE)]
    public void Minor_uses_salary_cap_until_start_of_adult_year(RetirementWrapper wrapper)
    {
        var result = Project(wrapper, Plan with
        {
            CurrentAge = 16, RetirementAge = 19, AnnualGrossSalary = 900m, ExpectedReturn = 0m
        });
        Assert.Equal(new[] { 900m, 900m, 2_000m }, result.Years.Select(y => y.Contribution));
        Assert.Equal(3_800m, result.BrokerageNet);
    }

    [Theory]
    [InlineData(RetirementWrapper.IKE, false, 8000)]
    [InlineData(RetirementWrapper.IKZE, false, 4000)]
    [InlineData(RetirementWrapper.IKZE, true, 6000)]
    public void Cap_is_applied_to_each_years_uncapped_plan(RetirementWrapper wrapper, bool selfEmployed, int cap)
    {
        var result = Project(wrapper, Plan with
        {
            RetirementAge = 43, AnnualContribution = 16_000m, ContributionGrowth = -0.5m,
            SelfEmployed = selfEmployed, ExpectedReturn = 0m
        });
        Assert.Equal(new[] { (decimal)cap, cap, 4_000m }, result.Years.Select(y => y.Contribution));
        Assert.Equal(2m * cap + 4_000m, result.BrokerageNet);
    }

    [Theory]
    [InlineData(59, false, 4, true)]
    [InlineData(58, false, 4, false)]
    [InlineData(54, true, 4, true)]
    [InlineData(54, false, 4, false)]
    [InlineData(53, true, 4, false)]
    [InlineData(59, false, 3, false)]
    public void Ike_exit_requires_both_closing_age_and_contribution_history(
        int age, bool pension, int prior, bool qualified)
    {
        var result = Project(RetirementWrapper.IKE, Plan with
        {
            CurrentAge = age, RetirementAge = age + 1, EarlyPension = pension, PriorContributionYears = prior
        });
        var row = Assert.Single(result.Years);
        Assert.Equal(qualified, row.QualifiedExit);
        Assert.Equal(2_200m, row.Balance); // Prior years are a count, not a starting balance.
        Assert.Equal(qualified ? 2_200m : 2_160m, result.Net);
        Assert.Equal(2_160m, result.BrokerageNet);
        Assert.Equal(0m, result.FirstYearRefund);
    }

    [Theory]
    [InlineData(4, 0, false)]
    [InlineData(5, 0, true)]
    [InlineData(6, 0, true)]
    [InlineData(6, 1, true)]
    public void Ike_alternative_uses_only_known_payment_history(int years, int prior, bool qualified)
    {
        var result = Project(RetirementWrapper.IKE, Plan with
        {
            CurrentAge = 60, RetirementAge = 60 + years, ContributionGrowth = -1m,
            PriorContributionYears = prior
        });
        Assert.Single(result.Years, y => y.Contribution > 0m);
        Assert.Equal(qualified, result.Years.Last().QualifiedExit);
    }

    [Theory]
    [InlineData(1945, 2, true)]
    [InlineData(1946, 2, false)]
    [InlineData(1948, 3, true)]
    [InlineData(1949, 3, false)]
    public void Ike_preserves_grandfathered_contribution_year_requirements(int birthYear, int prior, bool qualified)
    {
        int age = Plan.Year - birthYear;
        var result = Project(RetirementWrapper.IKE, Plan with
        {
            CurrentAge = age, RetirementAge = age + 1, PriorContributionYears = prior
        });
        Assert.Equal(qualified, Assert.Single(result.Years).QualifiedExit);
    }

    [Theory]
    [InlineData(63, 4, 2000, false)]
    [InlineData(64, 3, 2000, false)]
    [InlineData(64, 4, 0, false)]
    [InlineData(64, 4, 2000, true)]
    public void Ikze_requires_age_65_and_five_positive_years(int age, int prior, int deposit, bool qualified)
    {
        var result = Project(RetirementWrapper.IKZE, Plan with
        {
            CurrentAge = age, RetirementAge = age + 1, PriorContributionYears = prior,
            AnnualContribution = deposit
        });
        Assert.Equal(qualified, Assert.Single(result.Years).QualifiedExit);
    }

    [Theory]
    [InlineData(9000, 0)]
    [InlineData(11000, 100)]
    [InlineData(49000, 200)]
    [InlineData(51000, 400)]
    [InlineData(52000, 600)]
    public void Ikze_refund_is_the_change_in_progressive_pit(int salary, int refund)
    {
        var result = Project(RetirementWrapper.IKZE, Plan with { AnnualGrossSalary = salary });
        Assert.Equal((decimal)refund, result.FirstYearRefund);
        Assert.Equal((decimal)refund, Assert.Single(result.Years).Refund);
    }

    [Fact]
    public void Early_ikze_liquidation_adds_the_entire_balance_to_salary()
    {
        var result = Project(RetirementWrapper.IKZE, Plan);
        // 49,000 salary: the first 1,000 of the withdrawal costs 10%, the remaining 1,200 costs 30%.
        Assert.Equal(2_200m - 460m + 200m, result.Net);
    }

    [Fact]
    public void Ikze_reinvests_end_of_year_refunds_outside_wrapper_and_taxes_only_sidecar_gains()
    {
        var result = Project(RetirementWrapper.IKZE, Plan with
        {
            CurrentAge = 63, RetirementAge = 65, PriorContributionYears = 3
        });
        Assert.Collection(result.Years, first =>
        {
            Assert.Equal((2027, 64), (first.Year, first.Age));
            Assert.False(first.QualifiedExit);
            Assert.Equal(200m, first.RefundBalance);
            Assert.Equal(2_200m, first.Balance);
        }, last =>
        {
            Assert.Equal((2028, 65), (last.Year, last.Age));
            Assert.True(last.QualifiedExit);
            Assert.Equal(200m, last.Refund);
            Assert.Equal(420m, last.RefundBalance);
            Assert.Equal(4_620m, last.Balance);
            Assert.Equal(4_620m, last.BrokerageBalance);
            Assert.Equal(4_620m * 0.92m + 420m - 20m * 0.20m, last.Net);
            Assert.Equal(4_620m - 620m * 0.20m, last.BrokerageNet);
            Assert.Equal(last.Net, result.Net);
            Assert.Equal(last.BrokerageNet, result.BrokerageNet);
        });
    }

    [Fact]
    public void Losses_do_not_generate_negative_belka_tax()
    {
        var result = Project(RetirementWrapper.IKE, Plan with { ExpectedReturn = -0.25m });
        Assert.Equal(1_500m, result.Net);
        Assert.Equal(1_500m, result.BrokerageNet);
    }

    [Fact]
    public void Oki_threshold_applies_annually_to_post_growth_assets_not_deposits()
    {
        var result = Project(RetirementWrapper.OKI, Plan with
        {
            CurrentAge = 18, RetirementAge = 21, AnnualContribution = 10_000m
        });
        var rows = result.Years.ToArray();
        Assert.Equal(new[] { 0m, 1_210m, 2_407.90m }, rows.Select(y => y.AssetTax));
        Assert.Equal(new[] { 11_000m, 21_890m, 32_671.10m }, rows.Select(y => y.Balance));
        Assert.Equal(32_671.10m, result.Net); // No second tax on liquidation.
        Assert.Equal(36_410m, rows.Last().BrokerageBalance);
        Assert.Equal(35_128m, result.BrokerageNet);
        Assert.Equal(0m, result.FirstYearRefund);

        var above = Project(RetirementWrapper.OKI, Plan with { AnnualContribution = 20_000m });
        Assert.Equal(20_000m, Assert.Single(above.Years).Contribution);
    }

    [Fact]
    public void Real_net_deflates_terminal_after_tax_value_for_each_projected_year()
    {
        var result = Project(RetirementWrapper.IKE, Plan with { RetirementAge = 42, Inflation = 0.05m });
        Assert.Equal(4_496m, result.Net);
        Assert.Equal(result.Net / (1.05m * 1.05m), result.RealNet, 2);
    }

    [Theory]
    [InlineData(RetirementWrapper.IKE)]
    [InlineData(RetirementWrapper.IKZE)]
    [InlineData(RetirementWrapper.OKI)]
    public void Zero_volatility_simulation_collapses_to_deterministic_after_tax_net(RetirementWrapper wrapper)
    {
        var input = Plan with { RetirementAge = 48, Volatility = 0m };
        var nominal = Project(wrapper, input);
        Assert.Null(nominal.Band);
        var simulated = Project(wrapper, input with { Seed = 84 });
        Assert.NotNull(simulated.Band);
        Assert.Equal(nominal.Net, simulated.Net);
        foreach (var percentile in new[] { simulated.Band.P10, simulated.Band.P50, simulated.Band.P90 })
            Assert.Equal(nominal.Net, percentile, 2);
    }

    [Fact]
    public void Seed_controls_terminal_band_but_does_not_change_base_projection()
    {
        var input = Plan with { RetirementAge = 55, Seed = 123, Volatility = 0.20m };
        var a = Project(RetirementWrapper.IKZE, input);
        var b = Project(RetirementWrapper.IKZE, input);
        var c = Project(RetirementWrapper.IKZE, input with { Seed = 456 });
        Assert.NotNull(a.Band);
        Assert.NotNull(b.Band);
        Assert.NotNull(c.Band);
        Assert.True(a.Band.P10 < a.Band.P50 && a.Band.P50 < a.Band.P90);
        var percentiles = (a.Band.P10, a.Band.P50, a.Band.P90);
        Assert.Equal(percentiles, (b.Band.P10, b.Band.P50, b.Band.P90));
        Assert.NotEqual(percentiles, (c.Band.P10, c.Band.P50, c.Band.P90));
        Assert.Equal(a.Net, c.Net);
    }

    public static IEnumerable<object[]> InvalidInputs()
    {
        yield return [Plan with { RetirementAge = Plan.CurrentAge }];
        yield return [Plan with { RetirementAge = int.MaxValue }];
        yield return [Plan with { PriorContributionYears = -1 }];
        yield return [Plan with { AnnualContribution = -1m }];
        yield return [Plan with { AnnualGrossSalary = -1m }];
        yield return [Plan with { Inflation = -1m }];
        yield return [Plan with { ExpectedReturn = -1.01m }];
        yield return [Plan with { ContributionGrowth = -1.01m }];
        yield return [Plan with { Volatility = -0.01m, Seed = 1 }];
        yield return [Plan with { ExpectedReturn = decimal.MaxValue }];
        yield return [Plan with { ContributionGrowth = decimal.MaxValue, RetirementAge = 42 }];
        yield return [Plan with { Inflation = decimal.MaxValue, RetirementAge = 42 }];
        yield return [Plan with { Volatility = decimal.MaxValue, Seed = 1 }];
    }

    [Theory]
    [MemberData(nameof(InvalidInputs))]
    public void Invalid_or_extreme_inputs_raise_validation_errors_not_arithmetic_errors(ProjectionInput input) =>
        Assert.ThrowsAny<ArgumentException>(() => Project(RetirementWrapper.IKE, input));

    [Fact]
    public void Projection_rejects_mismatched_year_and_unknown_wrapper()
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            RetirementProjection.Calculate(RetirementWrapper.IKE, Plan, Rules(Plan.Year - 1)));
        Assert.ThrowsAny<ArgumentException>(() => Project((RetirementWrapper)999, Plan));
    }

    [Fact]
    public void Projection_rejects_inverted_pit_brackets()
    {
        var rules = Rules();
        rules.PitAllowance = rules.PitThreshold + 1m;
        Assert.ThrowsAny<ArgumentException>(() => RetirementProjection.Calculate(RetirementWrapper.IKZE, Plan, rules));
    }
}
