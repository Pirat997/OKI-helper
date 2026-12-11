using System.Globalization;
using System.Text.Json;

namespace Oki.Domain.Tests;

public class RetirementComparisonTests
{
    // Deliberately unlike the statutory defaults: all math must come from the supplied configuration.
    private static TaxYearConfig Rules(int year = 2027) => new()
    {
        Year = year, IkeLimit = 8_000m, IkzeLimit = 4_000m, IkzeSelfEmployedLimit = 6_000m,
        OkiLimit = 11_000m, PitAllowance = 10_000m, PitThreshold = 50_000m,
        PitLowerRate = 0.10m, PitUpperRate = 0.30m, BelkaRate = 0.20m,
        IkzeExitRate = 0.08m, OkiTaxRate = 0.10m, PitLinearRate = 0.15m
    };

    private static ComparisonInput Input(int age = 30, int retire = 60, decimal salary = 8_000m,
        decimal monthly = 2_000m, decimal rate = 0.05m, EmploymentType type = EmploymentType.Employment,
        decimal? ikeCap = null, decimal? ikzeCap = null) =>
        new(age, retire, salary, monthly, rate, type, ikeCap, ikzeCap);

    private static ComparisonResult Compare(ComparisonInput input) => RetirementComparison.Calculate(input, Rules());

    private static StrategyResult Strategy(ComparisonResult r, string id) => r.Strategies.Single(s => s.Id == id);
    private static StrategyHorizon At(ComparisonResult r, string id, int years) =>
        Strategy(r, id).Horizons.Single(h => h.Years == years);

    private static decimal Pit(decimal income) =>
        Math.Max(0, Math.Min(income, 50_000m) - 10_000m) * 0.10m + Math.Max(0, income - 50_000m) * 0.30m;

    // Value after n yearly deposits made at the start of each year.
    private static decimal Annuity(decimal yearly, decimal rate, int n)
    {
        decimal balance = 0;
        for (int i = 0; i < n; i++) balance = (balance + yearly) * (1 + rate);
        return balance;
    }

    private static string Pln(decimal v) => v.ToString("N0", CultureInfo.InvariantCulture) + " PLN";

    [Fact]
    public void Linear_taxpayer_gets_linear_refund_and_early_exit_is_taxed_standalone_on_the_scale()
    {
        var input = Input(salary: 8_000m, monthly: 500m, rate: 0m, type: EmploymentType.SelfEmployedLinear);
        var ikze = At(Compare(input), "IKZE", 5);
        var part = Assert.Single(ikze.Components);
        Assert.Equal(6_000m, part.YearlyAmount); // self-employed limit
        Assert.Equal(0.15m * 6_000m * 5, part.TaxBenefit);
        Assert.False(part.Qualified);
        Assert.Equal(Pit(30_000m), part.ExitTax);
        Assert.Equal(30_000m - Pit(30_000m) + 4_500m, ikze.FinalNet);

        var scale = At(Compare(input with { EmploymentType = EmploymentType.SelfEmployedScale }), "IKZE", 5);
        Assert.Equal((Pit(96_000m) - Pit(90_000m)) * 5, scale.TaxBenefit);
        Assert.Equal(Pit(126_000m) - Pit(96_000m), Assert.Single(scale.Components).ExitTax);
    }

    [Fact]
    public void Linear_refund_is_rate_times_contribution_and_qualified_exit_uses_flat_rate()
    {
        var noSalary = At(Compare(Input(salary: 0m, monthly: 500m, type: EmploymentType.SelfEmployedLinear)), "IKZE", 5);
        Assert.Equal(0.15m * 6_000m * 5, noSalary.TaxBenefit);

        var qualified = Compare(Input(age: 40, retire: 65, salary: 8_000m, monthly: 500m, rate: 0m,
            type: EmploymentType.SelfEmployedLinear));
        var part = Assert.Single(At(qualified, "IKZE", 25).Components);
        Assert.True(part.Qualified);
        Assert.Equal(0.08m * 6_000m * 25, part.ExitTax);
        Assert.Equal(0m, part.EarlyExitPenalty);
    }

    [Fact]
    public void Existing_projection_results_ignore_the_linear_flag_unless_set()
    {
        var input = new ProjectionInput(2027, 30, 40, 4_000m, 0.05m, 0m, 0m, 96_000m);
        var plain = RetirementProjection.Calculate(RetirementWrapper.IKZE, input, Rules());
        Assert.Equal(1_200m, plain.FirstYearRefund);
        var linear = RetirementProjection.Calculate(RetirementWrapper.IKZE, input with { LinearTax = true }, Rules());
        Assert.Equal(600m, linear.FirstYearRefund);
    }

    public static TheoryData<string, ComparisonInput> InvalidInputs() => new()
    {
        { "currentAge", Input(age: 17) },
        { "currentAge", Input(age: 101, retire: 102) },
        { "retirementAge", Input(age: 40, retire: 40) },
        { "retirementAge", Input(age: 40, retire: 101) },
        { "monthlyGrossSalary", Input(salary: -1m) },
        { "monthlyContribution", Input(monthly: 0m) },
        { "expectedReturn", Input(rate: -0.11m) },
        { "expectedReturn", Input(rate: 0.21m) },
        { "employmentType", Input(type: (EmploymentType)7) },
        { "ikeYearlyCap", Input(ikeCap: 8_001m) },
        { "ikeYearlyCap", Input(ikeCap: -1m) },
        { "ikzeYearlyCap", Input(ikzeCap: 4_001m) },
        { "ikzeYearlyCap", Input(type: EmploymentType.SelfEmployedScale, ikzeCap: 6_001m) },
        { "ikzeYearlyCap", Input(ikzeCap: -0.01m) },
    };

    [Theory]
    [MemberData(nameof(InvalidInputs))]
    public void Invalid_input_is_reported_per_field(string field, ComparisonInput input)
    {
        Assert.Contains(field, RetirementComparison.Validate(input, Rules()).Keys);
        Assert.Throws<ArgumentException>(() => Compare(input));
    }

    [Fact]
    public void Caps_up_to_the_applicable_limit_are_valid_and_limit_depends_on_employment()
    {
        Assert.Empty(RetirementComparison.Validate(Input(ikeCap: 8_000m, ikzeCap: 4_000m), Rules()));
        Assert.Empty(RetirementComparison.Validate(Input(ikeCap: 0m, ikzeCap: 0m), Rules()));
        Assert.Empty(RetirementComparison.Validate(Input(type: EmploymentType.SelfEmployedLinear, ikzeCap: 6_000m), Rules()));
        Assert.Empty(RetirementComparison.Validate(Input(age: 18, retire: 100, rate: 0.2m), Rules()));
        Assert.Equal(["currentAge"], RetirementComparison.Validate(Input(age: 17), null).Keys);
        Assert.Equal(["taxYear"], RetirementComparison.Validate(Input(), Rules(2026)).Keys);
        Assert.Empty(RetirementComparison.Validate(Input(salary: 1_000_000_001m, monthly: 1_000_000_001m), Rules()));
    }

    [Fact]
    public void Start_year_is_never_before_the_first_oki_year()
    {
        Assert.Equal(2027, RetirementComparison.StartYear(new DateOnly(2026, 12, 11)));
        Assert.Equal(2031, RetirementComparison.StartYear(new DateOnly(2031, 1, 1)));
    }

    [Fact]
    public void Every_strategy_invests_the_same_yearly_total_at_every_horizon()
    {
        var r = Compare(Input(monthly: 2_500m, ikeCap: 3_000m, ikzeCap: 1_000m));
        Assert.Equal(7, r.Strategies.Count);
        Assert.Equal([5, 10, 15, 30], r.Horizons);
        foreach (var s in r.Strategies)
        {
            Assert.Equal(30_000m, s.YearlySplit.Sum(a => a.YearlyAmount));
            foreach (var h in s.Horizons)
            {
                Assert.Equal(30_000m * h.Years, h.Contributions);
                Assert.Equal(h.Contributions, h.Components.Sum(c => c.Contributions));
            }
            Assert.Equal(30, s.Series.Count);
            Assert.All(s.Series, p => Assert.Equal(30_000m * (p.Age - 30), p.Contributions));
        }
    }

    [Fact]
    public void Remainder_goes_to_oki_when_the_strategy_has_it_otherwise_to_brokerage()
    {
        var r = Compare(Input(monthly: 2_000m)); // 24,000 a year; caps 8,000 IKE and 4,000 IKZE
        decimal[] Split(string id) => new[] { "IKE", "IKZE", "OKI", "Brokerage" }
            .Select(a => Strategy(r, id).YearlySplit.SingleOrDefault(x => x.Account == a)?.YearlyAmount ?? 0m).ToArray();
        Assert.Equal(new[] { 8_000m, 0, 0, 16_000m }, Split("IKE"));
        Assert.Equal(new[] { 0, 4_000m, 0, 20_000m }, Split("IKZE"));
        Assert.Equal(new[] { 0, 0, 24_000m, 0 }, Split("OKI"));
        Assert.Equal(new[] { 8_000m, 0, 16_000m, 0 }, Split("IKE+OKI"));
        Assert.Equal(new[] { 0, 4_000m, 20_000m, 0 }, Split("IKZE+OKI"));
        Assert.Equal(new[] { 8_000m, 4_000m, 0, 12_000m }, Split("IKE+IKZE"));
        Assert.Equal(new[] { 8_000m, 4_000m, 12_000m, 0 }, Split("IKE+IKZE+OKI"));

        var capped = Compare(Input(monthly: 2_000m, ikeCap: 1_000m, ikzeCap: 500m));
        Assert.Equal(22_500m, Strategy(capped, "IKE+IKZE+OKI").YearlySplit.Single(a => a.Account == "OKI").YearlyAmount);
        Assert.Equal(22_500m, Strategy(capped, "IKE+IKZE").YearlySplit.Single(a => a.Account == "Brokerage").YearlyAmount);
    }

    private static decimal DirectNet(RetirementWrapper w, ComparisonInput input, decimal amount)
    {
        var p = new ProjectionInput(2027, input.CurrentAge, input.RetirementAge, amount, input.ExpectedReturn, 0m, 0m,
            input.MonthlyGrossSalary * 12);
        return RetirementProjection.Calculate(w, p, Rules()).Net;
    }

    [Theory]
    [InlineData(8_000, "IKZE first", 4_000, 2_000)]
    [InlineData(0, "IKE first", 0, 6_000)]
    public void Fill_order_with_both_wrappers_below_caps_picks_the_higher_retirement_net(
        int salary, string expectedOrder, int ikze, int ike)
    {
        var input = Input(age: 30, retire: 65, salary: salary, monthly: 500m); // 6,000 < 8,000 + 4,000
        var split = Strategy(Compare(input), "IKE+IKZE");
        Assert.Equal(expectedOrder, split.FillOrder);
        Assert.Equal(ikze, split.YearlySplit.SingleOrDefault(a => a.Account == "IKZE")?.YearlyAmount ?? 0);
        Assert.Equal(ike, split.YearlySplit.SingleOrDefault(a => a.Account == "IKE")?.YearlyAmount ?? 0);

        var ikzeFirst = DirectNet(RetirementWrapper.IKZE, input, 4_000m) + DirectNet(RetirementWrapper.IKE, input, 2_000m);
        var ikeFirst = DirectNet(RetirementWrapper.IKE, input, 6_000m);
        Assert.Equal(Math.Max(ikzeFirst, ikeFirst), split.Horizons[^1].FinalNet, 6);
        Assert.Equal(expectedOrder == "IKZE first", ikzeFirst > ikeFirst);
    }

    [Fact]
    public void Fill_order_uses_the_higher_net_even_when_the_difference_is_under_one_pln()
    {
        var input = Input(age: 30, retire: 65, salary: 0m, monthly: 0.000001m);
        var split = Strategy(Compare(input), "IKE+IKZE");
        var annual = input.MonthlyContribution * 12;
        var ikzeFirst = DirectNet(RetirementWrapper.IKZE, input, annual);
        var ikeFirst = DirectNet(RetirementWrapper.IKE, input, annual);

        Assert.True(ikeFirst > ikzeFirst);
        Assert.True(ikeFirst - ikzeFirst < 1m);
        Assert.Equal("IKE first", split.FillOrder);
        Assert.Equal(ikeFirst, split.Horizons[^1].FinalNet);
    }

    [Fact]
    public void Qualifying_only_at_retirement_does_not_report_an_earlier_qualifying_age()
    {
        var r = Compare(Input(age: 55, retire: 60));
        var ike = r.EarlyExit.Single(e => e.Account == "IKE" && e.Years == 5);
        Assert.True(ike.Qualified);
        Assert.Null(ike.QualifiesAtAge);

        var ikzeResult = Compare(Input(age: 60, retire: 65));
        var ikze = ikzeResult.EarlyExit.Single(e => e.Account == "IKZE" && e.Years == 5);
        Assert.True(ikze.Qualified);
        Assert.Null(ikze.QualifiesAtAge);
    }

    [Fact]
    public void Fill_order_is_not_reported_when_the_caps_are_covered_or_irrelevant()
    {
        var r = Compare(Input(monthly: 2_000m));
        Assert.Null(Strategy(r, "IKE+IKZE").FillOrder);
        Assert.Null(Strategy(r, "IKE").FillOrder);
    }

    [Fact]
    public void Early_exit_taxes_and_penalty_are_reported_per_horizon_and_wrapper()
    {
        var r = Compare(Input(age: 30, retire: 60, salary: 8_000m, monthly: 2_000m, rate: 0.05m));
        EarlyExitScenario Scenario(string account, int years) =>
            r.EarlyExit.Single(e => e.Account == account && e.Years == years);

        foreach (var h in new[] { 5, 10, 15 })
        {
            var ike = Scenario("IKE", h);
            var gain = Annuity(8_000m, 0.05m, h) - 8_000m * h;
            Assert.False(ike.Qualified);
            Assert.Null(ike.QualifiesAtAge);
            Assert.Equal(0.20m * gain, ike.ExitTax, 6);
            Assert.Equal(0m, ike.ExitTaxIfQualified);
            Assert.Equal(0.20m * gain, ike.EarlyExitPenalty, 6);

            var ikze = Scenario("IKZE", h);
            var balance = Annuity(4_000m, 0.05m, h);
            Assert.False(ikze.Qualified);
            Assert.Null(ikze.QualifiesAtAge); // never reaches 65 before retiring at 60
            Assert.Equal(Pit(96_000m + balance) - Pit(96_000m), ikze.ExitTax, 6);
            Assert.Equal(0.08m * balance, ikze.ExitTaxIfQualified, 6);
            Assert.Equal(0.22m * balance, ikze.EarlyExitPenalty, 6);

            var oki = Scenario("OKI", h);
            Assert.True(oki.Qualified);
            Assert.Equal(31, oki.QualifiesAtAge);
            Assert.Equal(0m, oki.EarlyExitPenalty);
        }

        var ikeAtRetirement = Scenario("IKE", 30);
        Assert.True(ikeAtRetirement.Qualified);
        Assert.Equal(0m, ikeAtRetirement.EarlyExitPenalty);
        Assert.Equal(0m, ikeAtRetirement.ExitTax);
        Assert.False(Scenario("IKZE", 30).Qualified);

        // Penalties inside strategies agree with the standalone scenarios.
        var inStrategy = Assert.Single(At(r, "IKE", 10).Components, c => c.Account == "IKE");
        Assert.Equal(Scenario("IKE", 10).EarlyExitPenalty, inStrategy.EarlyExitPenalty);
        Assert.Equal(Scenario("IKE", 10).Qualified, inStrategy.Qualified);
    }

    [Fact]
    public void Unfunded_wrapper_reports_qualification_without_a_penalty()
    {
        var r = Compare(Input(age: 30, retire: 65, ikeCap: 0m));
        var ike = r.EarlyExit.Single(e => e.Account == "IKE" && e.Years == 5);
        Assert.Equal(0m, ike.YearlyAmount);
        Assert.Equal(0m, ike.EarlyExitPenalty);
        Assert.False(ike.Qualified);
        Assert.Equal(60, ike.QualifiesAtAge);
        Assert.DoesNotContain(Strategy(r, "IKE").YearlySplit, a => a.Account == "IKE");
    }

    [Theory]
    [InlineData(30, 62, new[] { 5, 10, 15, 32 })]
    [InlineData(30, 42, new[] { 5, 10, 12 })]
    [InlineData(30, 35, new[] { 5 })]
    [InlineData(30, 36, new[] { 5, 6 })]
    public void Fixed_horizons_not_below_retirement_are_dropped(int age, int retire, int[] expected)
    {
        var r = Compare(Input(age: age, retire: retire));
        Assert.Equal(expected, r.Horizons);
        Assert.All(r.Strategies, s => Assert.Equal(expected, s.Horizons.Select(h => h.Years)));
        Assert.Equal(expected, r.Rankings.Select(x => x.Years));
        Assert.Equal(expected, r.EarlyExit.Select(e => e.Years).Distinct());
    }

    [Fact]
    public void A_shorter_horizon_equals_a_run_that_retires_then()
    {
        var long_ = Compare(Input(age: 30, retire: 62, salary: 12_000m, monthly: 2_000m));
        var short_ = Compare(Input(age: 30, retire: 40, salary: 12_000m, monthly: 2_000m));
        foreach (var s in short_.Strategies)
        {
            var a = s.Horizons[^1];
            var b = Strategy(long_, s.Id).Horizons.Single(h => h.Years == 10);
            Assert.Equal(a.FinalNet, b.FinalNet);
            Assert.Equal(a.Taxes, b.Taxes);
            Assert.Equal(a.TaxBenefit, b.TaxBenefit);
        }
    }

    [Fact]
    public void Metrics_are_consistent_and_effective_return_matches_the_growth_rate()
    {
        var r = Compare(Input(age: 30, retire: 60, salary: 12_000m, monthly: 500m, rate: 0.05m));
        foreach (var s in r.Strategies)
            foreach (var h in s.Horizons)
            {
                Assert.Equal(h.Contributions + h.TaxBenefit + h.Growth - h.Taxes, h.FinalNet, 6);
                Assert.Equal(h.FinalNet, h.Components.Sum(c => c.FinalNet), 6);
                Assert.Equal(h.Taxes, h.Components.Sum(c => c.Taxes), 6);
                Assert.All(h.Components, c => Assert.Equal(c.Contributions + c.TaxBenefit + c.Growth - c.Taxes, c.FinalNet, 6));
                Assert.Equal(h.FinalNet, s.Series[h.Years - 1].Net, 6);
            }
        var ike = At(r, "IKE", 30);
        Assert.Equal(0m, ike.Taxes);
        Assert.Equal(0m, ike.TaxBenefit);
        Assert.Equal(6_000m * 30, ike.Contributions);
        Assert.InRange(ike.EffectiveReturn!.Value, 0.048, 0.052);
        Assert.True(ike.TaxSavedVsBrokerage > 0);
        Assert.True(At(r, "IKZE", 30).TaxBenefit > 0);
    }

    [Fact]
    public void Ties_are_broken_by_fewer_accounts_then_ikze_ike_oki()
    {
        // Zero caps make every IKE/IKZE-only strategy a plain brokerage and every OKI one an OKI-only run.
        var r = Compare(Input(age: 30, retire: 60, monthly: 2_000m, ikeCap: 0m, ikzeCap: 0m));
        var retirement = r.Rankings[^1];
        int Rank(string id) => retirement.Ranking.Single(x => x.Id == id).Rank;
        decimal Net(string id) => retirement.Ranking.Single(x => x.Id == id).FinalNet;

        string[] brokerageGroup = ["IKZE", "IKE", "IKE+IKZE"];
        string[] okiGroup = ["OKI", "IKZE+OKI", "IKE+OKI", "IKE+IKZE+OKI"];
        Assert.All(brokerageGroup, id => Assert.Equal(Net("IKE"), Net(id)));
        Assert.All(okiGroup, id => Assert.Equal(Net("OKI"), Net(id)));
        Assert.Equal(brokerageGroup, brokerageGroup.OrderBy(Rank));
        Assert.Equal(okiGroup, okiGroup.OrderBy(Rank));
        var okiLeads = Net("OKI") > Net("IKE");
        Assert.Equal(1, Rank(okiLeads ? "OKI" : "IKZE"));
        Assert.Equal(7, Rank(okiLeads ? "IKE+IKZE" : "IKE+IKZE+OKI"));
        Assert.Equal(Net("OKI") > Net("IKE") ? "OKI" : "IKZE", retirement.BestSingleId);
        Assert.Equal(retirement.Ranking[0].Id, retirement.BestId);
    }

    [Fact]
    public void Ranking_is_ordered_by_final_net_and_deterministic()
    {
        var input = Input(age: 30, retire: 65, salary: 20_000m, monthly: 2_500m);
        var r = Compare(input);
        foreach (var ranking in r.Rankings)
        {
            Assert.Equal(Enumerable.Range(1, 7), ranking.Ranking.Select(x => x.Rank));
            for (int i = 1; i < 7; i++)
                Assert.True(ranking.Ranking[i].FinalNet <= ranking.Ranking[i - 1].FinalNet + 1m);
            foreach (var x in ranking.Ranking)
            {
                var h = At(r, x.Id, ranking.Years);
                Assert.Equal(x.Rank, h.Rank);
                Assert.Equal(x.FinalNet, h.FinalNet);
            }
            var singles = ranking.Ranking.Where(x => x.Id is "IKE" or "IKZE" or "OKI").ToList();
            Assert.Equal(singles.Max(x => x.FinalNet), singles.Single(x => x.Id == ranking.BestSingleId).FinalNet, 0);
        }
        Assert.Equal(r.Rankings[^1].BestId, r.RecommendedId);
        Assert.Equal(r.Rankings[^1].BestSingleId, r.BestSingleId);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Assert.Equal(JsonSerializer.Serialize(r, json), JsonSerializer.Serialize(Compare(input), json));
    }

    [Fact]
    public void Explanation_numbers_match_the_results()
    {
        var r = Compare(Input(age: 30, retire: 65, salary: 20_000m, monthly: 2_500m));
        foreach (var ranking in r.Rankings)
        {
            var e = ranking.Explanation;
            var win = ranking.Ranking[0];
            Assert.Contains(Pln(win.FinalNet), e.Headline);
            Assert.Contains(ranking.Years.ToString(), e.Headline);
            Assert.Contains(win.Id, e.Headline);
            Assert.Equal(Strategy(r, win.Id).YearlySplit, e.YearlySplit);
            Assert.Contains(e.Lines, l => l.StartsWith("Yearly split: ")
                && e.YearlySplit.All(a => l.Contains(a.Account) && l.Contains(a.YearlyAmount.ToString("N0", CultureInfo.InvariantCulture))));

            ExplanationDelta Delta(string versus) => e.Deltas.Single(d => d.Versus == versus);
            Assert.Equal(win.FinalNet - ranking.Ranking[1].FinalNet, Delta("second").Difference);
            Assert.Equal(ranking.Ranking[1].Id, Delta("second").StrategyId);
            Assert.Equal(win.FinalNet - ranking.Ranking[2].FinalNet, Delta("third").Difference);
            Assert.Equal(win.FinalNet - ranking.BrokerageFinalNet, Delta("brokerage").Difference);
            Assert.Equal(Math.Round(Delta("brokerage").Difference / ranking.BrokerageFinalNet * 100, 1),
                Delta("brokerage").DifferencePercent);
            if (ranking.BestSingleId != win.Id)
                Assert.Equal(win.FinalNet - ranking.Ranking.Single(x => x.Id == ranking.BestSingleId).FinalNet,
                    Delta("bestSingle").Difference);
            else Assert.DoesNotContain(e.Deltas, d => d.Versus == "bestSingle");
            foreach (var d in e.Deltas) Assert.Contains(e.Lines, l => l.Contains(Pln(Math.Abs(d.Difference))));
            Assert.InRange(e.Factors.Count, 0, 3);
        }

        var best = r.Rankings[^1];
        Assert.Equal(r.Rankings.Where(x => x.Years < best.Years && x.BestId != best.BestId).Count(),
            best.Explanation.EarlyWithdrawalNotes.Count);
        Assert.NotEmpty(best.Explanation.EarlyWithdrawalNotes);
        foreach (var other in r.Rankings.Where(x => x.Years < best.Years && x.BestId != best.BestId))
        {
            var note = Assert.Single(best.Explanation.EarlyWithdrawalNotes, n => n.Contains($"after {other.Years} years"));
            Assert.Contains(other.BestId, note);
            Assert.Contains(best.BestId, note);
            var gain = other.Ranking.Single(x => x.Id == other.BestId).FinalNet
                - other.Ranking.Single(x => x.Id == best.BestId).FinalNet;
            Assert.Contains(Pln(gain), note);
            foreach (var c in At(r, best.BestId, other.Years).Components.Where(c => c.EarlyExitPenalty > 0))
                Assert.Contains($"an early {c.Account} withdrawal costs {Pln(c.EarlyExitPenalty)}", note);
        }
        Assert.All(r.Rankings.Where(x => x.Years < best.Years), x => Assert.Empty(x.Explanation.EarlyWithdrawalNotes));
    }

    [Fact]
    public void Explanation_factors_name_the_rules_that_apply()
    {
        var r = Compare(Input(age: 30, retire: 65, salary: 20_000m, monthly: 2_500m, ikeCap: 1_000m, ikzeCap: 4_000m));
        var all = r.Rankings.SelectMany(x => x.Explanation.Factors).ToList();
        Assert.Contains(all, f => f.StartsWith("IKZE refund: "));
        Assert.Contains(all, f => f.StartsWith("Yearly caps: "));
        Assert.Contains(all, f => f.Contains("is not qualified"));
    }

    [Fact]
    public void Oki_asset_tax_factor_appears_when_the_winner_pays_it()
    {
        var config = Rules();
        config.OkiTaxRate = 0.001m; // a light asset tax keeps OKI ahead of a taxable brokerage
        var r = RetirementComparison.Calculate(Input(age: 30, retire: 60, monthly: 2_000m, rate: 0.07m,
            ikeCap: 0m, ikzeCap: 0m), config);
        var paying = r.Rankings.Where(x => At(r, x.BestId, x.Years).Components
            .Any(c => c.Account == "OKI" && c.Taxes > 0)).ToList();
        Assert.NotEmpty(paying);
        foreach (var x in paying)
        {
            var oki = At(r, x.BestId, x.Years).Components.Single(c => c.Account == "OKI");
            Assert.Contains(x.Explanation.Factors, f => f.StartsWith("OKI asset tax: " + Pln(oki.Taxes)));
        }
    }

    [Fact]
    public void Sensitivity_covers_fixed_rates_plus_the_requested_one()
    {
        var r = Compare(Input(rate: 0.05m));
        Assert.Equal([0.04m, 0.05m, 0.07m, 0.10m], r.Sensitivity.Select(s => s.Rate));
        Assert.Equal([false, true, false, false], r.Sensitivity.Select(s => s.IsRequested));
        var requested = r.Sensitivity.Single(s => s.IsRequested);
        Assert.Equal(r.RecommendedId, requested.WinnerId);
        foreach (var v in requested.Values) Assert.Equal(At(r, v.Id, 30).FinalNet, v.FinalNet);

        var plain = Compare(Input(rate: 0.07m));
        Assert.Equal([0.04m, 0.07m, 0.10m], plain.Sensitivity.Select(s => s.Rate));
        Assert.Single(plain.Sensitivity, s => s.IsRequested);

        // Another rate is just another run of the same engine.
        var at10 = Compare(Input(rate: 0.10m));
        var s10 = r.Sensitivity.Single(s => s.Rate == 0.10m);
        Assert.Equal(at10.RecommendedId, s10.WinnerId);
        foreach (var v in s10.Values) Assert.Equal(At(at10, v.Id, 30).FinalNet, v.FinalNet);
        Assert.All(r.Sensitivity, s => Assert.Equal(7, s.Values.Count));
    }

    [Fact]
    public void Assumptions_list_the_limits_used_and_notes()
    {
        var r = Compare(Input(type: EmploymentType.SelfEmployedLinear, ikeCap: 5_000m));
        var a = r.Assumptions;
        Assert.Equal(2027, a.TaxYear);
        Assert.Equal(24_000m, a.YearlyTotal);
        Assert.Equal(5_000m, a.IkeYearlyCap);
        Assert.Equal(6_000m, a.IkzeYearlyCap);
        Assert.Equal(6_000m, a.IkzeLimit);
        Assert.Equal(0.15m, a.PitLinearRate);
        Assert.Contains(a.Notes, n => n.Contains("ZUS"));
        Assert.Contains(a.Notes, n => n.Contains("provisional"));
        Assert.Contains(a.Notes, n => n.Contains("verify"));
    }

    [Fact]
    public void Config_defaults_include_the_linear_rate()
    {
        Assert.All(TaxYearConfig.SeedData(), c => Assert.Equal(0.19m, c.PitLinearRate));
        Assert.Equal(0.19m, new TaxYearConfig().PitLinearRate);
    }
}
