using System.Text.Json;

namespace Oki.Domain.Tests;

public class IkeIkzeComparisonTests
{
    [Fact]
    public void IkzeFeedbackPreservesLongHorizonTieRangeBeyondTheCap()
    {
        var rules = Rules();
        rules.IkzeSelfEmployedLimit = 12_000m;
        rules.PitLinearRate = 1m;
        rules.BelkaRate = 0m;
        rules.IkzeExitRate = 0.8333333333333333333333333334m;
        var result = Run(new(18, 100, EmploymentType.SelfEmployedLinear, null, 12_000_000m, 500m, 0.20m), rules);
        var tie = result.SalarySensitivity.Modes.Single(m => m.RefundMode == "IKZE").BreakEven;

        Assert.Equal("TieRange", tie.Reason);
        Assert.Equal(new ComparisonBreakEvenBand(12_000m, 12_000_000m), Assert.Single(tie.TieBands));
    }

    [Fact]
    public void IkzeFeedbackHandlesNearlyCoincidentYoungReliefKnotsAtHighIncome()
    {
        var rules = Rules();
        rules.PitLowerRate = 0m;
        rules.PitUpperRate = 1m;
        rules.PitThreshold = 10_000_000m;
        rules.YoungReliefLimit = 0.00000001m;
        var result = Run(new(18, 100, EmploymentType.Employment, 1_000_000m, null, 400m, 0.20m), rules);
        var mode = result.SalarySensitivity.Modes.Single(m => m.RefundMode == "IKZE");

        Assert.Equal(result.Options.Single(x => x.Id == "IKZE" && x.RefundMode == "IKZE").Net,
            mode.Points.Single(p => p.Income == 1_000_000m).IkzeNet);
    }

    private static TaxYearConfig Rules() => TaxYearConfig.SeedData().First();
    private static ComparisonInput Scale(int age = 60, int retire = 65, decimal income = 200_000m,
        decimal monthlyBudget = 500m, decimal rate = 0m) =>
        new(age, retire, EmploymentType.SelfEmployedScale, null, income, monthlyBudget, rate);

    private static ComparisonResult Run(ComparisonInput input, TaxYearConfig? config = null) =>
        IkeIkzeComparison.Calculate(input, config ?? Rules());

    private static ComparisonOption Option(ComparisonResult r, string id, string mode = "Brokerage") =>
        r.Options.Single(x => x.Id == id && x.RefundMode == mode);
    private static ComparisonSalaryMode Salary(ComparisonResult r, string mode = "Brokerage") =>
        r.SalarySensitivity.Modes.Single(x => x.RefundMode == mode);

    [Fact]
    public void Separates_annual_budget_refunds_and_brokerage_overflow()
    {
        var config = Rules();
        config.IkeLimit = 500;
        var r = Run(Scale(monthlyBudget: 2_000, rate: 0.1m), config);
        Assert.Equal(12, r.Options.Count);
        Assert.Equal(new(0, 16_956, 7_044), Option(r, "IKZE", "IKE").YearlySplit);
        Assert.Equal(new(500, 16_956, 6_544), Option(r, "Both", "IKE").YearlySplit);
        Assert.Equal(new(500, 0, 23_500), Option(r, "IKE").YearlySplit);
        var spent = Option(r, "IKZE", "Spent");
        var taxable = Option(r, "IKZE");
        var sheltered = Option(r, "IKZE", "IKE");
        Assert.Contains("refunds only", sheltered.Label);
        Assert.Equal(120_000m, sheltered.Contributions);
        Assert.Equal(27_129.60m, sheltered.TotalRefunds);
        Assert.Equal(spent.TotalRefunds, sheltered.TotalRefunds);
        Assert.All(spent.Years, y => Assert.Equal(0m, y.RefundToIke + y.RefundToIkze + y.RefundToBrokerage));
        Assert.All(spent.Years, y => Assert.Equal(0m, y.RefundReceivable));
        Assert.All(sheltered.Years, y => Assert.Equal(y.Refund, y.RefundReceivable));
        Assert.Equal(0m, taxable.Years[0].RefundToBrokerage);
        Assert.Equal(0m, sheltered.Years[0].RefundToIke + sheltered.Years[0].RefundToBrokerage);
        Assert.Equal(sheltered.Years[0].RefundReceivable, sheltered.Years[0].Net - spent.Years[0].Net);
        for (int i = 1; i < sheltered.Years.Count; i++)
        {
            Assert.Equal(taxable.Years[i - 1].Refund, taxable.Years[i].RefundToBrokerage);
            Assert.Equal(500m, sheltered.Years[i].RefundToIke);
            Assert.Equal(4_925.92m, sheltered.Years[i].RefundToBrokerage);
        }
        var both = Option(r, "Both", "IKE");
        Assert.Equal(0m, both.Years[1].RefundToIke);
        Assert.Equal(both.Years[0].Refund, both.Years[1].RefundToBrokerage);
        Assert.Equal(0m, sheltered.Years[0].IkeExitTax);
        Assert.Equal(9.50m, sheltered.Years[1].IkeExitTax); // First paid refund earns one year of growth.
        Assert.False(sheltered.Years[^1].IkeQualified);
        Assert.True(taxable.Net > spent.Net);
        Assert.Equal(taxable.Net, sheltered.Net); // Both tax the same gains until the IKE qualifies.
        var capped = Option(r, "IKZE", "IKZE");
        Assert.Equal(taxable.Years, capped.Years);
        Assert.Equal(taxable.Net, capped.Net);
        Assert.All(capped.Years, y =>
        {
            Assert.Equal(16_956m, y.IkzeContribution);
            Assert.Equal(0m, y.RefundToIkze);
        });
        Assert.Equal(sheltered.Net - r.BrokerageNet, sheltered.VsBrokerage);
        Assert.All(r.Options, x => Assert.Equal(r.BrokerageNet, x.Years[^1].BrokerageNet));
    }

    [Fact]
    public void Refunds_paid_into_Ikze_next_year_grow_and_increase_the_next_deduction()
    {
        var input = Scale(rate: 0.1m);
        var r = Run(input);
        var feedback = Option(r, "IKZE", "IKZE");
        decimal[] deposits = [6_000m, 7_920m, 8_534.4m, 8_731.008m, 8_793.92256m];
        decimal[] refunds = [1_920m, 2_534.4m, 2_731.008m, 2_793.92256m, 2_814.0552192m];
        Assert.Equal(new ComparisonSplit(0, 6_000, 0), feedback.YearlySplit);
        Assert.Equal(deposits, feedback.Years.Select(y => y.IkzeContribution));
        Assert.Equal(refunds, feedback.Years.Select(y => y.Refund));
        Assert.Equal(refunds, feedback.Years.Select(y => y.RefundReceivable));
        Assert.Equal(refunds.Prepend(0m).Take(5), feedback.Years.Select(y => y.RefundToIkze));
        Assert.All(feedback.Years, y => Assert.Equal(0m, y.RefundToIke + y.RefundToBrokerage));
        Assert.Equal(30_000m, feedback.Contributions);
        Assert.Equal(refunds.Sum(), feedback.TotalRefunds);

        var balance = deposits.Aggregate(0m, (total, deposit) => (total + deposit) * 1.1m);
        var final = feedback.Years[^1];
        Assert.True(final.IkzeQualified);
        Assert.Equal(balance * 0.10m, final.IkzeExitTax);
        Assert.Equal(balance * 0.90m + refunds[^1], feedback.Net);
        foreach (var mode in new[] { "Brokerage", "IKE", "Spent" })
        {
            Assert.True(feedback.Net > Option(r, "IKZE", mode).Net);
            Assert.Equal(Option(r, "IKE", mode).Net, Option(r, "IKE", "IKZE").Net);
        }

        var atFourPercent = r.ReturnSensitivity.Single(x => x.Rate == 0.04m);
        var direct = Run(input with { ExpectedReturn = 0.04m });
        foreach (var option in direct.Options.Where(x => x.RefundMode == "IKZE"))
            Assert.Equal(option.Net, Assert.Single(atFourPercent.Values,
                x => x.Id == option.Id && x.RefundMode == "IKZE").Net);
    }

    [Fact]
    public void Ikze_mode_early_exit_keeps_the_retirement_fill_order_even_when_shortening_changes_it()
    {
        var input = Scale(age: 55, monthlyBudget: 3_000m, rate: 0.04m);
        var r = Run(input);
        var retirement = Option(r, "Both", "IKZE");
        Assert.Equal("IKZE first", retirement.FillOrder);
        Assert.Equal(new ComparisonSplit(19_044, 16_956, 0), retirement.YearlySplit);
        var checkpoint = Assert.Single(r.EarlyExit, x => x.Id == "Both" && x.RefundMode == "IKZE" && x.Years == 5);
        var year = retirement.Years[4];
        Assert.Equal(60, checkpoint.Age);
        Assert.Equal(retirement.FillOrder, checkpoint.FillOrder);
        Assert.Equal(year.Net, checkpoint.Net);
        Assert.Equal(year.IkzeExitTax, checkpoint.IkzeExitTax);
        Assert.True(checkpoint.IkeQualified);
        Assert.False(checkpoint.IkzeQualified);
        var ikzeBalance = Enumerable.Repeat(16_956m, 5).Aggregate(0m, (total, deposit) => (total + deposit) * 1.04m);
        Assert.Equal(ikzeBalance * 0.32m, checkpoint.IkzeExitTax);

        var reoptimized = Option(Run(input with { RetirementAge = 60 }), "Both", "IKZE");
        Assert.Equal("IKE first", reoptimized.FillOrder);
        Assert.True(reoptimized.Net > checkpoint.Net);
    }

    [Fact]
    public void Refund_only_ike_qualifies_after_five_funded_deposit_years_not_five_refunds_earned()
    {
        var input = Scale(age: 59, retire: 65, rate: 0.1m);
        var r = Run(input);
        var ike = Option(r, "IKZE", "IKE");
        var checkpoint = Assert.Single(r.EarlyExit, x => x.Id == "IKZE" && x.RefundMode == "IKE");
        Assert.Equal(64, checkpoint.Age);
        Assert.False(checkpoint.IkeQualified);
        Assert.True(checkpoint.IkeExitTax > 0);
        Assert.Single(ike.Years, y => y.RefundToIke == 0);
        Assert.True(ike.Years[^1].IkeQualified);
        Assert.Equal(0m, ike.Years[^1].IkeExitTax);
        Assert.Equal(ike.Years[^1].Refund, ike.Years[^1].RefundReceivable);
        Assert.True(ike.Net > Option(r, "IKZE").Net);
        Assert.Equal(Option(Run(input with { RetirementAge = 64 }), "IKZE", "IKE").Net, checkpoint.Net);
    }

    [Fact]
    public void Both_selects_the_better_fill_order_for_each_refund_mode()
    {
        var input = Scale(monthlyBudget: 3_000, rate: 0.04m);
        var r = Run(input);
        Assert.Equal("IKZE first", Option(r, "Both").FillOrder);
        Assert.Equal(new(19_044, 16_956, 0), Option(r, "Both").YearlySplit);
        Assert.Equal("IKE first", Option(r, "Both", "Spent").FillOrder);
        Assert.Equal(new(28_260, 7_740, 0), Option(r, "Both", "Spent").YearlySplit);
        Assert.Equal("Both", r.Recommendation.Id);
        Assert.Equal("IKE", r.Recommendations.Single(x => x.RefundMode == "Spent").Id);
    }

    [Fact]
    public void Early_exits_use_gains_tax_for_ike_and_scale_pit_for_ikze()
    {
        var input = Scale(age: 55, retire: 70, income: 100_000, rate: 0.1m);
        var r = Run(input);
        var firstIke = Option(r, "IKE").Years[0];
        Assert.Equal(114m, firstIke.IkeExitTax);
        Assert.False(firstIke.IkeQualified);
        var firstIkze = Option(r, "IKZE").Years[0];
        Assert.Equal(792m, firstIkze.IkzeExitTax); // 6,600 at 12%, on top of 100,000 in the exit year.
        var checkpoints = r.EarlyExit.Where(x => x.RefundMode == "Brokerage" && x.Id == "IKZE").ToArray();
        Assert.Equal(new[] { 5, 10, 15 }, checkpoints.Select(x => x.Years));
        Assert.False(checkpoints[0].IkzeQualified);
        Assert.True(checkpoints[1].IkzeQualified);
        // 30,000 on top of 100,000 crosses the bracket (20,000 at 12%, 10,000 at 32%).
        // A same-year base with the 6,000 deduction would instead tax the withdrawal at 4,400.
        Assert.Equal(5_600m, Run(input with { ExpectedReturn = 0 }).EarlyExit
            .Single(x => x.Years == 5 && x.Id == "IKZE" && x.RefundMode == "Brokerage").IkzeExitTax);
        Assert.True(r.EarlyExit.Single(x => x.Years == 5 && x.Id == "IKE" && x.RefundMode == "Brokerage").IkeQualified);
    }

    [Fact]
    public void Linear_refund_is_limited_by_income_and_early_exit_uses_standalone_pit()
    {
        var input = Scale(age: 35, retire: 40, monthlyBudget: 1_000, income: 8_000) with
        { EmploymentType = EmploymentType.SelfEmployedLinear };
        var ikze = Option(Run(input), "IKZE");
        Assert.Equal(1_520m, ikze.Years[0].Refund);
        Assert.Equal(3_600m, ikze.Years[^1].IkzeExitTax);
        Assert.Equal(64_000m, ikze.Net);
    }

    [Fact]
    public void Under_26_uses_contribution_age_for_refunds_and_next_anniversary_age_for_exit_tax()
    {
        var input = new ComparisonInput(25, 30, EmploymentType.Employment, 7_000m, null, 500m, 0m);
        var r = Run(input);
        var ikze = Option(r, "IKZE");
        Assert.Equal(0m, ikze.Years[0].TaxableIncome);
        Assert.Equal(0m, ikze.Years[0].Refund);
        Assert.Equal(Rules().Year, ikze.Years[0].Year);
        Assert.Equal(26, ikze.Years[0].Age);
        Assert.Equal(720m, ikze.Years[0].IkzeExitTax);
        Assert.Equal(69_483.60m, ikze.Years[1].TaxableIncome);
        Assert.Equal(720m, ikze.Years[1].Refund);
        Assert.Equal(0m, ikze.Years[1].RefundToBrokerage);
        Assert.Equal(720m, ikze.Years[2].RefundToBrokerage);
        Assert.Equal(720m, Option(Run(input with { YoungRelief = false }), "IKZE").Years[0].Refund);
        var feedback = Option(r, "IKZE", "IKZE").Years;
        Assert.Equal(new[] { 0m, 0m, 720m, 806.4m, 816.768m }, feedback.Select(y => y.RefundToIkze));
        Assert.Equal(new[] { 0m, 720m, 806.4m, 816.768m, 818.01216m }, feedback.Select(y => y.Refund));
        var salary = r.SalarySensitivity;
        Assert.Equal("MonthlyGrossSalary", salary.IncomeKind);
        Assert.Contains(salary.Thresholds, t => t.Kind == "YoungReliefLimit" && t.FromAge == 25 && t.ToAge == 25);
        Assert.Contains(salary.Thresholds, t => t.Kind == "UpperBracket" && t.FromAge == 26 && t.ToAge == 29);
        Assert.Contains(salary.Thresholds, t => t.Kind == "UpperBracket" && t.FromAge == 25 && t.ToAge == 25);
    }

    [Fact]
    public void Early_exit_checkpoint_at_26_uses_adult_pit_even_when_all_contribution_years_had_young_relief()
    {
        var input = new ComparisonInput(21, 30, EmploymentType.Employment, 7_000m, null, 500m, 0m);
        var result = Run(input);
        var checkpoint = Assert.Single(result.EarlyExit, x => x.Years == 5 && x.Id == "IKZE" && x.RefundMode == "IKE");
        Assert.Equal(26, checkpoint.Age);
        Assert.Equal(3_600m, checkpoint.IkzeExitTax);
        var rows = Option(result, "IKZE", "IKE").Years;
        Assert.Equal(0m, rows[3].IkzeExitTax); // Exit at 25, still within young relief.
        Assert.All(rows.Take(5), y => Assert.Equal(0m, y.Refund));
        Assert.Equal(Option(Run(input with { RetirementAge = 26 }), "IKZE", "IKE").Net, checkpoint.Net);
    }

    [Fact]
    public void Salary_sweep_finds_exit_only_pit_knot_when_retiring_at_26()
    {
        var input = new ComparisonInput(25, 26, EmploymentType.Employment, 7_000m, null, 500m, 0m);
        var r = Run(input);
        // Adult taxable income = gross * (1 - 13.71%) - 3,000; PIT starts when income + 6,000 exceeds 30,000.
        var endOfTie = decimal.Round(27_000m / (12 * 0.8629m));
        var lowIncomeTie = new ComparisonBreakEvenBand(0, endOfTie);
        var spent = Salary(r, "Spent").BreakEven;
        Assert.Equal("TieRange", spent.Reason);
        Assert.Equal(lowIncomeTie, Assert.Single(spent.TieBands));

        var feedback = Salary(r, "IKZE");
        // At high enough income the deduction and withdrawal both land entirely in the upper bracket.
        Assert.Equal("Multiple", feedback.BreakEven.Reason);
        Assert.Contains(lowIncomeTie, feedback.BreakEven.TieBands);
        Assert.Equal(r.SalarySensitivity.MaxIncome, feedback.BreakEven.TieBands[^1].ToIncome);
        Assert.Equal(-720m, Assert.Single(feedback.Points, p => p.Income == 7_000m).Advantage);
        Assert.Empty(feedback.IkzeRecommendationBands);
    }

    [Theory]
    [InlineData(25, 26)]
    [InlineData(23, 30)]
    [InlineData(59, 65)]
    public void Salary_sweep_matches_direct_projections_across_refund_modes(int age, int retirement)
    {
        var config = Rules();
        config.IkeLimit = 500m; // Exercise both the refund cap and overflow into brokerage.
        var input = new ComparisonInput(age, retirement, EmploymentType.Employment, 7_000m, null, 500m, 0.07m);
        var r = Run(input, config);
        foreach (var income in new[] { 2_500m, 3_000m, 7_000m, 15_000m })
        {
            var direct = Run(input with { MonthlyGrossSalary = income }, config);
            foreach (var mode in r.SalarySensitivity.Modes)
            {
                var point = Assert.Single(mode.Points, x => x.Income == income);
                Assert.Equal(Option(direct, "IKE", mode.RefundMode).Net, point.IkeNet);
                Assert.Equal(Option(direct, "IKZE", mode.RefundMode).Net, point.IkzeNet);
            }
        }
    }

    [Fact]
    public void Break_even_is_mode_specific_and_in_the_stated_income_units()
    {
        var r = Run(Scale());
        var sweep = r.SalarySensitivity;
        Assert.Equal("YearlyTaxableIncome", sweep.IncomeKind);
        Assert.InRange(sweep.InputIncome, sweep.MinIncome, sweep.MaxIncome);
        Assert.Contains(sweep.Thresholds, x => x.Kind == "UpperBracket" && x.Income == 120_000m);
        Assert.Equal(35_000m, Salary(r).BreakEven.Income);
        Assert.Equal(35_000m, Salary(r, "IKE").BreakEven.Income);
        Assert.Equal("Unique", Salary(r).BreakEven.Reason);
        Assert.Equal("IkeAlwaysWins", Salary(r, "Spent").BreakEven.Reason);
        Assert.Null(Salary(r, "Spent").BreakEven.Income);
        var point = Salary(r).Points.Single(x => x.Income == sweep.InputIncome);
        Assert.Equal(Option(r, "IKZE").Net - Option(r, "IKE").Net, point.Advantage);
        Assert.Equal(22m, point.AdvantagePercent);
    }

    [Fact]
    public void Early_exit_break_even_detects_multiple_crossings_and_flat_ties()
    {
        var r = Run(Scale(age: 30, retire: 35, rate: -0.02m));
        var result = Salary(r).BreakEven;
        Assert.Equal("Multiple", result.Reason);
        Assert.Null(result.Income);
        Assert.Contains(result.TieBands, band => band.FromIncome == 0 && band.ToIncome > 0);
        Assert.True(result.TieBands.Count >= 3);
        var points = Salary(r).Points;
        Assert.Contains(points, x => x.Income is > 10_000 and < 30_000 && x.Advantage < 0);
        Assert.Contains(points, x => x.Income is > 40_000 and < 80_000 && x.Advantage > 0);
        Assert.Contains(points, x => x.Income is > 100_000 and < 120_000 && x.Advantage < 0);
        Assert.Contains(points, x => x.Income > 130_000 && x.Advantage > 0);
    }

    [Fact]
    public void Early_scale_exit_tie_ends_when_feedback_balance_reaches_the_upper_pit_bracket()
    {
        var input = Scale(age: 30, retire: 35);
        var r = Run(input);
        var mode = Salary(r, "IKZE");
        // All five deposits yield a 12% deduction here, but the withdrawal pushes some of the balance into 32% PIT.
        const decimal balance = 6_000m + 6_720m + 6_806.4m + 6_816.768m + 6_818.01216m;
        const decimal knot = 120_000m - balance;
        Assert.Equal("Multiple", mode.BreakEven.Reason);
        Assert.Contains(new ComparisonBreakEvenBand(36_818m, 86_839m), mode.BreakEven.TieBands);
        Assert.Contains(new ComparisonBreakEvenBand(36_000m, 90_000m), Salary(r).BreakEven.TieBands);
        Assert.Empty(mode.IkzeRecommendationBands);
        var point = Assert.Single(mode.Points, p => Math.Abs(p.Income - knot) < 0.000001m);
        Assert.Equal(0m, point.Advantage, precision: 8);

        foreach (var (income, expectedAdvantage) in new[] { (knot - 1m, 0m), (knot + 1m, -0.20m) })
        {
            var direct = Run(input with { YearlyTaxableIncome = income });
            Assert.Equal(expectedAdvantage, Option(direct, "IKZE", "IKZE").Net - Option(direct, "IKE", "IKZE").Net);
        }
    }

    [Fact]
    public void Employment_flat_tie_starts_at_the_refund_knot_not_the_next_chart_sample()
    {
        var config = Rules();
        config.IkzeExitRate = config.PitUpperRate;
        var input = new ComparisonInput(35, 65, EmploymentType.Employment, 15_000m, null, 500m, 0m);
        var result = Salary(Run(input, config)).BreakEven;
        Assert.Equal("TieRange", result.Reason);
        Assert.Null(result.Income);
        var band = Assert.Single(result.TieBands);
        Assert.Equal(12_458m, band.FromIncome);
        Assert.Equal(30_000m, band.ToIncome);
    }

    [Fact]
    public void Full_range_tie_does_not_invent_a_break_even_salary()
    {
        var config = Rules();
        config.IkzeLimit = config.IkzeSelfEmployedLimit = 0m;
        var r = Run(Scale(), config);
        Assert.All(r.SalarySensitivity.Modes, mode =>
        {
            Assert.Equal("AlwaysTied", mode.BreakEven.Reason);
            Assert.Null(mode.BreakEven.Income);
            Assert.Equal(new ComparisonBreakEvenBand(r.SalarySensitivity.MinIncome, r.SalarySensitivity.MaxIncome),
                Assert.Single(mode.BreakEven.TieBands));
            Assert.Empty(mode.IkzeRecommendationBands);
        });
        Assert.All(r.Options.Where(x => x.RefundMode == "IKZE"), option =>
            Assert.All(option.Years, year =>
            {
                Assert.Equal(0m, year.IkzeContribution);
                Assert.Equal(0m, year.RefundToIkze);
                Assert.Equal(0m, year.RefundReceivable);
            }));
    }

    [Fact]
    public void Ikze_salary_tie_starts_at_the_last_feedback_deduction_knot()
    {
        var config = Rules();
        config.IkzeExitRate = config.PitLowerRate;
        var input = Scale();
        var r = Run(input, config);
        var mode = Salary(r, "IKZE");
        // The fifth deduction saturates at the budget plus four successive refunds:
        // 30,000 + 6,000 + 720 + 86.4 + 10.368 + 1.24416.
        const decimal knot = 36_818.01216m;
        Assert.Equal("TieRange", mode.BreakEven.Reason);
        Assert.Null(mode.BreakEven.Income);
        Assert.Equal(new ComparisonBreakEvenBand(36_818m, 120_000m), Assert.Single(mode.BreakEven.TieBands));
        var point = Assert.Single(mode.Points, p => Math.Abs(p.Income - knot) < 0.000001m);
        Assert.Equal(0m, point.Advantage, precision: 8);
        Assert.Equal(new ComparisonBreakEvenBand(36_000m, 120_000m),
            Assert.Single(Salary(r).BreakEven.TieBands));

        decimal AdvantageAt(decimal income)
        {
            var direct = Run(input with { YearlyTaxableIncome = income }, config);
            return Option(direct, "IKZE", "IKZE").Net - Option(direct, "IKE", "IKZE").Net;
        }
        Assert.True(AdvantageAt(knot - 0.01m) < 0m);
        Assert.Equal(0m, AdvantageAt(knot + 0.01m));
        Assert.True(AdvantageAt(120_000.01m) > 0m);
        var recommendation = Assert.Single(mode.IkzeRecommendationBands);
        Assert.Equal(120_000.01m, recommendation.FromIncome, precision: 10);
        Assert.Equal(r.SalarySensitivity.MaxIncome, recommendation.ToIncome);
        AssertBandsMatchRecommendations(input, config, r, knot - 0.01m, knot + 0.01m,
            120_000.009m, 120_000.01m, 120_000.02m);
    }

    [Fact]
    public void Recommendation_starts_at_a_grosz_of_advantage_not_at_the_head_to_head_tie()
    {
        var config = Rules();
        config.PitLowerRate = 0.20m;
        var input = Scale();
        var r = Run(input, config);
        foreach (var refundMode in new[] { "Brokerage", "IKE" })
        {
            var mode = Salary(r, refundMode);
            Assert.Equal(33_000m, mode.BreakEven.Income);
            // Five years at 20% gives one PLN of net advantage per PLN over the tie.
            var band = Assert.Single(mode.IkzeRecommendationBands);
            Assert.Equal(33_000.01m, band.FromIncome, precision: 10);
            Assert.Equal(r.SalarySensitivity.MaxIncome, band.ToIncome);
            Assert.True(band.FromInclusive);
            Assert.True(band.ToInclusive);
        }
        Assert.Empty(Salary(r, "Spent").IkzeRecommendationBands);
        AssertBandsMatchRecommendations(input, config, r, 33_000m, 33_000.009m, 33_000.01m, 33_000.02m);
    }

    [Fact]
    public void Bands_include_Both_when_the_IKE_first_split_beats_single_wrappers()
    {
        var input = Scale(income: 38_000, monthlyBudget: 3_000, rate: 0.04m);
        var r = Run(input);
        Assert.True(Option(r, "IKZE").Net < Option(r, "IKE").Net);
        Assert.Equal("IKE first", Option(r, "Both").FillOrder);
        Assert.Equal("Both", r.Recommendation.Id);
        Assert.Contains(Salary(r).IkzeRecommendationBands,
            band => band.FromIncome < input.YearlyTaxableIncome && band.ToIncome > input.YearlyTaxableIncome);
        AssertBandsMatchRecommendations(input, Rules(), r, 30_000m, 38_000m, 100_000m, 200_000m);
    }

    [Fact]
    public void Recommendation_bands_keep_the_gap_between_early_exit_PIT_bracket_crossings()
    {
        var input = Scale(age: 30, retire: 35, rate: -0.02m);
        var r = Run(input);
        var bands = Salary(r).IkzeRecommendationBands;
        Assert.Equal(2, bands.Count);
        Assert.InRange(bands[0].FromIncome, 30_000m, 40_000m);
        Assert.InRange(bands[0].ToIncome, 90_000m, 120_000m);
        Assert.InRange(bands[1].FromIncome, 120_000m, 130_000m);
        Assert.Equal(r.SalarySensitivity.MaxIncome, bands[1].ToIncome);
        AssertBandsMatchRecommendations(input, Rules(), r,
            0m, 40_000m, 110_000m, 130_000m,
            bands[0].FromIncome - 0.0001m, bands[0].FromIncome + 0.0001m,
            bands[0].ToIncome - 0.0001m, bands[0].ToIncome + 0.0001m,
            bands[1].FromIncome - 0.0001m, bands[1].FromIncome + 0.0001m);
    }

    [Fact]
    public void Employment_bands_use_monthly_gross_and_employment_tax_knots()
    {
        var config = Rules();
        config.IkeLimit = 500m;
        var input = new ComparisonInput(23, 30, EmploymentType.Employment, 7_000m, null, 2_000m, -0.02m);
        var r = Run(input, config);
        AssertBandsMatchRecommendations(input, config, r, 2_500m, 3_000m, 7_000m, 10_000m, 12_500m,
            15_000m, 18_000m, 20_000m, 25_000m, 30_000m);
        foreach (var mode in r.SalarySensitivity.Modes)
        {
            foreach (var band in mode.IkzeRecommendationBands)
            {
                var probes = new[] { band.FromIncome - 0.0001m, band.FromIncome + 0.0001m,
                    band.ToIncome - 0.0001m, band.ToIncome + 0.0001m };
                AssertBandsMatchRecommendations(input, config, r,
                    probes.Where(x => x >= 0 && x <= r.SalarySensitivity.MaxIncome).ToArray());
            }
        }
    }

    [Fact]
    public void Full_range_recommendation_uses_the_same_json_interval_shape_as_tie_bands()
    {
        var config = Rules();
        config.IkeLimit = 0m;
        config.IkzeExitRate = 0m;
        var input = Scale(rate: 0.04m) with { EmploymentType = EmploymentType.SelfEmployedLinear };
        var r = Run(input, config);
        foreach (var mode in r.SalarySensitivity.Modes)
        {
            var expected = new ComparisonBreakEvenBand(0, r.SalarySensitivity.MaxIncome);
            Assert.Equal(expected, Assert.Single(mode.IkzeRecommendationBands));
            var json = JsonSerializer.SerializeToElement(mode, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var band = Assert.Single(json.GetProperty("ikzeRecommendationBands").EnumerateArray());
            Assert.Equal(expected.FromIncome, band.GetProperty("fromIncome").GetDecimal());
            Assert.Equal(expected.ToIncome, band.GetProperty("toIncome").GetDecimal());
            Assert.True(band.GetProperty("fromInclusive").GetBoolean());
            Assert.True(band.GetProperty("toInclusive").GetBoolean());
        }
    }

    private static void AssertBandsMatchRecommendations(ComparisonInput input, TaxYearConfig config,
        ComparisonResult sweep, params decimal[] incomes)
    {
        foreach (var income in incomes)
        {
            var direct = Run(input.EmploymentType == EmploymentType.Employment
                ? input with { MonthlyGrossSalary = income }
                : input with { YearlyTaxableIncome = income }, config);
            foreach (var recommendation in direct.Recommendations)
            {
                var bands = Salary(sweep, recommendation.RefundMode).IkzeRecommendationBands;
                var inBand = bands.Any(b =>
                    (income > b.FromIncome || income == b.FromIncome && b.FromInclusive) &&
                    (income < b.ToIncome || income == b.ToIncome && b.ToInclusive));
                Assert.True(inBand == (recommendation.YearlySplit.Ikze > 0 && recommendation.VsBrokerage >= 0.01m),
                    $"Band mismatch for {recommendation.RefundMode} at income {income}: {recommendation}");
            }
        }
    }

    [Fact]
    public void Matches_requested_return_row_and_uses_annual_dated_contributions_for_xirr()
    {
        var r = Run(Scale(rate: 0.07m));
        Assert.Equal(new[] { 0.04m, 0.07m, 0.10m }, r.ReturnSensitivity.Select(x => x.Rate));
        var row = Assert.Single(r.ReturnSensitivity, x => x.IsRequested);
        Assert.Equal(r.BrokerageNet, row.BrokerageNet);
        foreach (var value in row.Values) Assert.Equal(Option(r, value.Id, value.RefundMode).Net, value.Net);
        Assert.InRange(Option(r, "IKE").EffectiveReturn!.Value, 0.0699, 0.0701);
        Assert.True(r.BrokerageEffectiveReturn < Option(r, "IKE").EffectiveReturn);
    }

    [Fact]
    public void Validates_required_income_fields_and_bounds_without_tax_config()
    {
        var input = new ComparisonInput(17, 101, EmploymentType.Employment,
            decimal.MaxValue, 10, decimal.MaxValue, 0.21m);
        Assert.Equal(new[] { "currentAge", "expectedReturn", "monthlyBudget", "monthlyGrossSalary", "retirementAge", "yearlyTaxableIncome" },
            IkeIkzeComparison.Validate(input).Keys.Order(StringComparer.Ordinal));
        Assert.Throws<ArgumentException>(() => Run(input));
        Assert.Contains("yearlyTaxableIncome", IkeIkzeComparison.Validate(Scale() with { YearlyTaxableIncome = null }));
        Assert.Contains("employmentType", IkeIkzeComparison.Validate(Scale() with { EmploymentType = (EmploymentType)99 }));
        Assert.Empty(IkeIkzeComparison.Validate(Scale(income: 0, rate: -0.10m)));
        var max = new ComparisonInput(18, 100, EmploymentType.Employment, IkeIkzeComparison.MaxMonthlyGrossSalary,
            null, IkeIkzeComparison.MaxMonthlyBudget, 0.20m);
        Assert.Equal(82, Option(Run(max), "IKZE").Years.Count);
    }
}
