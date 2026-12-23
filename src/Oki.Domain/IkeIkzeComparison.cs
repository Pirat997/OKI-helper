using System.Globalization;
using Oki.Domain.Portfolio;

namespace Oki.Domain;

public enum EmploymentType { Employment, SelfEmployedScale, SelfEmployedLinear }

public record ComparisonInput(int CurrentAge, int RetirementAge, EmploymentType EmploymentType,
    decimal? MonthlyGrossSalary, decimal? YearlyTaxableIncome, decimal MonthlyBudget, decimal ExpectedReturn,
    bool? YoungRelief = null);

/// <summary>Annual allocation of the user's budget; does not include reinvested refunds.</summary>
public record ComparisonSplit(decimal Ike, decimal Ikze, decimal Brokerage);

/// <summary>
/// Year labels the contribution tax year; Age is the age at liquidation on the next anniversary, in Year + 1.
/// Refund is earned on this year's deduction; the RefundTo fields are deposits from the prior year's refund.
/// </summary>
public record ComparisonYear(int Year, int Age, decimal Contributions, decimal TaxableIncome, decimal Refund,
    decimal RefundToIke, decimal RefundToBrokerage, decimal Net, decimal BrokerageNet,
    bool IkeQualified, bool IkzeQualified, decimal IkeExitTax, decimal IkzeExitTax, decimal BrokerageExitTax)
{
    public decimal RefundToIkze { get; init; }
    /// <summary>This year's IKZE deposit from the budget and the prior refund combined, before any taxable-income limit on relief.</summary>
    public decimal IkzeContribution { get; init; }
    /// <summary>Retained refund not yet paid at this exit. Included in Net at face value, outside the accounts.</summary>
    public decimal RefundReceivable { get; init; }
}

public record ComparisonOption(string Id, string RefundMode, string? FillOrder, string Label,
    ComparisonSplit YearlySplit, decimal Contributions, decimal TotalRefunds, decimal Net,
    decimal VsBrokerage, decimal? VsBrokeragePercent, double? EffectiveReturn, IReadOnlyList<ComparisonYear> Years);

public record ComparisonRecommendation(string RefundMode, string Id, ComparisonSplit YearlySplit,
    decimal Net, decimal VsBrokerage, string Headline, IReadOnlyList<string> Factors);

public record ComparisonEarlyExit(int Years, int Age, string Id, string RefundMode, string? FillOrder,
    decimal Net, decimal BrokerageNet, bool IkeQualified, bool IkzeQualified, decimal IkeExitTax, decimal IkzeExitTax);

public record ComparisonSensitivityValue(string Id, string RefundMode, decimal Net);
public record ComparisonReturnSensitivity(decimal Rate, bool IsRequested, decimal BrokerageNet,
    IReadOnlyList<ComparisonSensitivityValue> Values);

public record ComparisonSalaryPoint(decimal Income, decimal IkeNet, decimal IkzeNet, decimal Advantage,
    decimal? AdvantagePercent);
public record ComparisonSalaryThreshold(string Kind, decimal Income, decimal TaxableIncome, int FromAge, int ToAge);
public record ComparisonBreakEvenBand(decimal FromIncome, decimal ToIncome,
    bool FromInclusive = true, bool ToInclusive = true);
public record ComparisonBreakEven(decimal? Income, string Reason, IReadOnlyList<ComparisonBreakEvenBand> TieBands);
/// <param name="RefundMode">How the model uses IKZE refunds.</param>
/// <param name="Points">Head-to-head IKE and IKZE projections.</param>
/// <param name="BreakEven">Head-to-head tie information, rounded to whole PLN.</param>
/// <param name="IkzeRecommendationBands">Intervals in the sweep's income units where the recommended split
/// contributes budget to IKZE and beats brokerage by at least one grosz. Endpoints are not rounded to whole PLN.</param>
public record ComparisonSalaryMode(string RefundMode, IReadOnlyList<ComparisonSalaryPoint> Points,
    ComparisonBreakEven BreakEven, IReadOnlyList<ComparisonBreakEvenBand> IkzeRecommendationBands);
public record ComparisonSalarySensitivity(string IncomeKind, decimal MinIncome, decimal MaxIncome, decimal InputIncome,
    IReadOnlyList<ComparisonSalaryThreshold> Thresholds, IReadOnlyList<ComparisonSalaryMode> Modes);

public record ComparisonAssumptions(int TaxYear, EmploymentType EmploymentType, bool YoungRelief,
    decimal YearlyBudget, decimal IkeLimit, decimal IkzeLimit, decimal FirstYearTaxableIncome,
    decimal PitAllowance, decimal PitThreshold, decimal PitLowerRate, decimal PitUpperRate, decimal PitLinearRate,
    decimal BelkaRate, decimal IkzeExitRate, IReadOnlyList<string> Notes, IReadOnlyList<string> VerifyNotes);

public record ComparisonResult(string EngineVersion, ComparisonAssumptions Assumptions, decimal BrokerageNet,
    double? BrokerageEffectiveReturn, IReadOnlyList<ComparisonOption> Options,
    IReadOnlyList<ComparisonRecommendation> Recommendations, IReadOnlyList<ComparisonEarlyExit> EarlyExit,
    IReadOnlyList<ComparisonReturnSensitivity> ReturnSensitivity, ComparisonSalarySensitivity SalarySensitivity)
{
    public ComparisonRecommendation Recommendation => Recommendations[0];
}

public static partial class IkeIkzeComparison
{
    public const string Version = "ike-ikze-comparison-v1";
    public const decimal MaxMonthlyGrossSalary = 1_000_000m;
    public const decimal MaxYearlyTaxableIncome = 12_000_000m;
    public const decimal MaxMonthlyBudget = 1_000_000m;

    public static Dictionary<string, string[]> Validate(ComparisonInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new Dictionary<string, string[]>();
        if (input.CurrentAge is < 18 or >= 100)
            errors["currentAge"] = ["Current age must be between 18 and 99."];
        if (input.RetirementAge <= input.CurrentAge || input.RetirementAge > 100)
            errors["retirementAge"] = ["Retirement age must be above the current age and at most 100."];
        switch (input.EmploymentType)
        {
            case EmploymentType.Employment:
                if (input.MonthlyGrossSalary is null or < 0 or > MaxMonthlyGrossSalary)
                    errors["monthlyGrossSalary"] = ["Monthly gross salary must be between 0 and 1,000,000 PLN."];
                if (input.YearlyTaxableIncome is not null)
                    errors["yearlyTaxableIncome"] = ["Supply monthly gross salary instead of yearly taxable income for employment."];
                break;
            case EmploymentType.SelfEmployedScale:
            case EmploymentType.SelfEmployedLinear:
                if (input.YearlyTaxableIncome is null or < 0 or > MaxYearlyTaxableIncome)
                    errors["yearlyTaxableIncome"] = ["Yearly taxable income must be between 0 and 12,000,000 PLN."];
                if (input.MonthlyGrossSalary is not null)
                    errors["monthlyGrossSalary"] = ["Supply yearly taxable income instead of monthly gross salary for self-employment."];
                break;
            default:
                errors["employmentType"] = ["Choose Employment, SelfEmployedScale or SelfEmployedLinear."];
                break;
        }
        if (input.MonthlyBudget is <= 0 or > MaxMonthlyBudget)
            errors["monthlyBudget"] = ["Monthly budget must be above 0 and at most 1,000,000 PLN."];
        if (input.ExpectedReturn is < -0.10m or > 0.20m)
            errors["expectedReturn"] = ["Expected return must be a fraction between -0.10 and 0.20."];
        return errors;
    }

    public static ComparisonResult Calculate(ComparisonInput input, TaxYearConfig config)
    {
        var errors = Validate(input);
        if (errors.Count != 0)
            throw new ArgumentException(string.Join(" ", errors.Values.SelectMany(x => x)), nameof(input));
        ArgumentNullException.ThrowIfNull(config);
        return CalculateValid(input, config);
    }

    private const string Ike = "IKE", Ikze = "IKZE", Both = "Both";
    private const string Brokerage = "Brokerage", Spent = "Spent";
    private static readonly string[] RefundModes = [Brokerage, Ike, Spent, Ikze];
    private const int IkeAge = 60, IkzeAge = 65, RequiredYears = 5;

    private record Allocation(string Id, ComparisonSplit Split, string? FillOrder = null);

    private static ComparisonResult CalculateValid(ComparisonInput input, TaxYearConfig config)
    {
        ValidateConfig(config);
        var model = new Model(input, config);
        var options = model.Options(input.ExpectedReturn, model.Horizon).Select(x =>
        {
            var last = x.Years[^1];
            var delta = last.Net - last.BrokerageNet;
            var label = (x.Plan.Id, x.Mode) switch
            {
                (Ikze, Ike) => "IKZE with IKE for refunds only (no budget paid into IKE)",
                _ => x.Plan.Id
            };
            return new ComparisonOption(x.Plan.Id, x.Mode, x.Plan.FillOrder, label, x.Plan.Split,
                last.Contributions, x.Years.Sum(y => y.Refund), last.Net, delta, Percent(delta, last.BrokerageNet),
                model.EffectiveReturn(last.Net), x.Years);
        }).ToArray();
        var recommendations = RefundModes.Select(mode => model.Recommend(options, mode)).ToArray();
        var early = new[] { 5, 10, 15 }.Where(n => n <= model.Horizon).SelectMany(n => options.Select(option =>
        {
            var year = option.Years[n - 1];
            return new ComparisonEarlyExit(n, year.Age, option.Id, option.RefundMode, option.FillOrder,
                year.Net, year.BrokerageNet, year.IkeQualified, year.IkzeQualified, year.IkeExitTax, year.IkzeExitTax);
        })).ToArray();
        var sensitivity = new[] { 0.04m, 0.07m, 0.10m, input.ExpectedReturn }.Distinct().Order().Select(rate =>
        {
            var (net, values) = rate == input.ExpectedReturn
                ? (options[0].Years[^1].BrokerageNet, options.Select(x => new ComparisonSensitivityValue(x.Id, x.RefundMode, x.Net)).ToArray())
                : model.Sensitivity(rate);
            return new ComparisonReturnSensitivity(rate, rate == input.ExpectedReturn, net, values);
        }).ToArray();
        var baseline = options[0].Years[^1].BrokerageNet;
        var assumptions = new ComparisonAssumptions(config.Year, input.EmploymentType, model.YoungRelief,
            model.Budget, config.IkeLimit, model.IkzeLimit, model.Taxable(model.InputIncome, input.CurrentAge),
            config.PitAllowance, config.PitThreshold, config.PitLowerRate, config.PitUpperRate, config.PitLinearRate,
            config.BelkaRate, config.IkzeExitRate,
            [
                "Nominal PLN, zero starting balances, constant income, returns, limits and tax rules. No inflation, fees or annual tax rounding.",
                "The full budget is invested at the start of each model year. IKZE refunds are paid in the following tax year and, if continuing, are modeled as invested at that year's start.",
                "Budget deposits use the annual limits first. Refunds directed to IKE or IKZE use remaining room in that account; excess goes to brokerage. Refunds invested in IKZE count toward that year's deduction.",
                "At exit, the last refund is still receivable. It is included at face value outside the accounts for reinvestment modes; spent refunds are excluded.",
                "The IKZE option uses no budget for IKE, even if an IKE account is used for refunds.",
                "Under-26 eligibility uses opening age for each tax year, including the exit year; employment income uses standard costs and estimated deductible ZUS.",
                "Liquidation is at the next anniversary, in the tax year after the row's contribution year and before any new deposits. Early IKZE withdrawal adds to that exit year's scale taxable income with no new IKZE deduction; for linear taxpayers it is taxed on the scale separately.",
                "Early-exit checkpoints are on or before retirement and use the retirement allocation. Effective return excludes spent refunds.",
                "Percent differences are shown as percentages (100 × difference / comparator). The headline assumes brokerage reinvestment."
            ],
            [
                "Verify the current limits, tax rules, other taxable income, filing status and your eligibility before acting.",
                "A qualified exit assumes age 60 and five years with actual IKE deposits, or age 65 and five IKZE contribution years. Other IKE qualification routes are not modelled.",
                "The salary sweep uses the displayed range only; break-even incomes are model estimates rounded to whole PLN.",
                "This is an illustration, not financial advice."
            ]);
        return new(Version, assumptions, baseline, model.EffectiveReturn(baseline), options,
            recommendations, early, sensitivity, model.SalarySensitivity());
    }

    private static decimal? Percent(decimal delta, decimal baseline) => baseline == 0 ? null : 100 * (delta / baseline);

    private static void ValidateConfig(TaxYearConfig c)
    {
        static bool InvalidRate(decimal rate) => rate is < 0 or > 1;
        if (c.Year is < 2012 or > 9900
            || c.IkeLimit < 0 || c.IkzeLimit < 0 || c.IkzeSelfEmployedLimit < 0
            || c.PitAllowance < 0 || c.PitThreshold < c.PitAllowance || c.PitUpperRate < c.PitLowerRate
            || c.ZusAnnualCap < 0 || c.EmploymentKup < 0 || c.YoungReliefLimit < 0
            || InvalidRate(c.ZusPensionDisabilityRate) || InvalidRate(c.ZusSicknessRate)
            || c.ZusPensionDisabilityRate + c.ZusSicknessRate > 1
            || InvalidRate(c.PitLowerRate) || InvalidRate(c.PitUpperRate) || InvalidRate(c.PitLinearRate)
            || InvalidRate(c.BelkaRate) || InvalidRate(c.IkzeExitRate))
            throw new ArgumentException("Invalid year, limits or tax rates.", nameof(c));
    }

    private sealed partial class Model(ComparisonInput p, TaxYearConfig c)
    {
        private bool Employment => p.EmploymentType == EmploymentType.Employment;
        private bool Linear => p.EmploymentType == EmploymentType.SelfEmployedLinear;
        public bool YoungRelief => Employment && p.CurrentAge < 26 && (p.YoungRelief ?? true);
        public decimal InputIncome => Employment ? p.MonthlyGrossSalary!.Value : p.YearlyTaxableIncome!.Value;
        public decimal Budget => 12 * p.MonthlyBudget;
        public int Horizon => p.RetirementAge - p.CurrentAge;
        public decimal IkzeLimit => Employment ? c.IkzeLimit : c.IkzeSelfEmployedLimit;

        public decimal Taxable(decimal income, int age) => Employment
            ? PolishIncomeTax.EmploymentTaxableIncome(income * 12, age, YoungRelief, c)
            : income;

        private Allocation SingleIke => Allocate(Ike, Math.Min(Budget, c.IkeLimit), 0);
        private Allocation SingleIkze => Allocate(Ikze, 0, Math.Min(Budget, IkzeLimit));

        private Allocation Allocate(string id, decimal ike, decimal ikze, string? order = null) =>
            new(id, new(ike, ikze, Budget - ike - ikze), order);

        private (Allocation IkzeFirst, Allocation IkeFirst) BothAllocations(Allocation ike, Allocation ikze) =>
            (Allocate(Both, Math.Min(Budget - ikze.Split.Ikze, c.IkeLimit), ikze.Split.Ikze, "IKZE first"),
             Allocate(Both, ike.Split.Ike, Math.Min(Budget - ike.Split.Ike, IkzeLimit), "IKE first"));

        public IEnumerable<(Allocation Plan, string Mode, ComparisonYear[] Years)> Options(decimal rate, int years)
        {
            var ike = SingleIke;
            var ikze = SingleIkze;
            var (ikzeFirst, ikeFirst) = BothAllocations(ike, ikze);
            var ikeRows = Series(ike, Brokerage, rate, InputIncome, years);
            foreach (var mode in RefundModes)
            {
                yield return (ike, mode, ikeRows);
                yield return (ikze, mode, Series(ikze, mode, rate, InputIncome, years));
                var zRows = Series(ikzeFirst, mode, rate, InputIncome, years);
                var iRows = ikeFirst.Split == ikzeFirst.Split ? zRows : Series(ikeFirst, mode, rate, InputIncome, years);
                yield return iRows[^1].Net > zRows[^1].Net
                    ? (ikeFirst, mode, iRows)
                    : (ikeFirst.Split == ikzeFirst.Split ? ikzeFirst with { FillOrder = null } : ikzeFirst, mode, zRows);
            }
        }

        public (decimal, ComparisonSensitivityValue[]) Sensitivity(decimal rate)
        {
            var scenarios = Options(rate, Horizon).ToArray();
            return (scenarios[0].Years[^1].BrokerageNet,
                scenarios.Select(x => new ComparisonSensitivityValue(x.Plan.Id, x.Mode, x.Years[^1].Net)).ToArray());
        }

        private ComparisonYear[] Series(Allocation plan, string mode, decimal rate, decimal income, int years)
        {
            var rows = new ComparisonYear[years];
            Run(plan, mode, rate, income, years, rows);
            return rows;
        }

        private decimal Run(Allocation plan, string mode, decimal rate, decimal income, int years, ComparisonYear[]? rows = null)
            => Project(plan, mode, rate, income, years, rows).Net;

        private decimal RefundDepositToIkze(decimal budgetIkze, decimal priorRefund) =>
            Math.Min(priorRefund, IkzeLimit - budgetIkze);

        private (decimal Net, bool UsesRefundIke) Project(Allocation plan, string mode, decimal rate, decimal income,
            int years, ComparisonYear[]? rows = null)
        {
            decimal ike = 0, ikeBasis = 0, ikze = 0, brokerage = 0, brokerageBasis = 0, baseline = 0, net = 0;
            decimal refundReceivable = 0;
            bool usesRefundIke = false;
            var (toIke, toIkze, overflow) = plan.Split;
            var factor = 1 + rate;
            int ikeYears = 0;
            for (int i = 0; i < years; i++)
            {
                int age = p.CurrentAge + i, exitAge = age + 1;
                var taxable = Taxable(income, age);
                var refundIke = mode == Ike ? Math.Min(refundReceivable, c.IkeLimit - toIke) : 0;
                var refundIkze = mode == Ikze ? RefundDepositToIkze(toIkze, refundReceivable) : 0;
                var ikzeContribution = toIkze + refundIkze;
                var refund = PolishIncomeTax.MarginalRefund(taxable, ikzeContribution, Linear, c);
                usesRefundIke |= refundIke > 0;
                var refundBrokerage = refundReceivable - refundIke - refundIkze;
                refundReceivable = mode == Spent ? 0 : refund;

                ike = (ike + toIke + refundIke) * factor;
                ikze = (ikze + ikzeContribution) * factor;
                brokerage = (brokerage + overflow + refundBrokerage) * factor;
                baseline = (baseline + Budget) * factor;
                ikeBasis += toIke + refundIke;
                brokerageBasis += overflow + refundBrokerage;
                if (toIke + refundIke > 0) ikeYears++;

                if (rows is null && i != years - 1) continue;
                bool ikeQualified = exitAge >= IkeAge && ikeYears >= RequiredYears;
                bool ikzeQualified = exitAge >= IkzeAge && i + 1 >= RequiredYears && toIkze > 0;
                var ikeTax = ikeQualified ? 0 : GainsTax(ike, ikeBasis);
                var ikzeTax = ikzeQualified ? ikze * c.IkzeExitRate
                    : EarlyIkzeExitTax(ikze, income, exitAge);
                var brokerageTax = GainsTax(brokerage, brokerageBasis);
                net = ike - ikeTax + ikze - ikzeTax + brokerage - brokerageTax + refundReceivable;
                if (rows is not null)
                {
                    var contributions = Budget * (i + 1);
                    rows[i] = new(c.Year + i, exitAge, contributions, taxable, refund, refundIke, refundBrokerage,
                        net, baseline - GainsTax(baseline, contributions), ikeQualified, ikzeQualified,
                        ikeTax, ikzeTax, brokerageTax)
                    {
                        RefundToIkze = refundIkze,
                        IkzeContribution = ikzeContribution,
                        RefundReceivable = refundReceivable
                    };
                }
            }
            return (net, usesRefundIke);
        }

        private decimal EarlyIkzeExitTax(decimal balance, decimal income, int exitAge)
        {
            if (balance == 0) return 0;
            var taxable = Linear ? 0 : Taxable(income, exitAge);
            return PolishIncomeTax.Pit(taxable + balance, c) - PolishIncomeTax.Pit(taxable, c);
        }

        private decimal GainsTax(decimal balance, decimal basis) => Math.Max(0, balance - basis) * c.BelkaRate;

        public double? EffectiveReturn(decimal net)
        {
            var flows = Enumerable.Range(0, Horizon)
                .Select(i => new CashFlow(new(c.Year + i, 1, 1), -Budget))
                .Append(new(new(c.Year + Horizon, 1, 1), net)).ToArray();
            return XirrCalculator.Calculate(flows);
        }

        private const decimal MeaningfulAdvantage = 0.01m;

        private static int WrapperCount(ComparisonSplit split, bool usesRefundIke) =>
            (split.Ike > 0 || usesRefundIke ? 1 : 0) + (split.Ikze > 0 ? 1 : 0);

        private static T SelectWrapper<T>(T[] candidates, Func<T, decimal> net, Func<T, int> wrapperCount)
        {
            var best = candidates.Max(net);
            // Avoid recommending an extra account for less than a grosz of modelled improvement.
            return candidates.Where(x => best - net(x) < MeaningfulAdvantage).OrderBy(wrapperCount).First();
        }

        public ComparisonRecommendation Recommend(ComparisonOption[] options, string mode)
        {
            var winner = SelectWrapper(options.Where(x => x.RefundMode == mode).ToArray(),
                x => x.Net, x => WrapperCount(x.YearlySplit, x.Years.Any(y => y.RefundToIke > 0)));
            var split = winner.YearlySplit;
            var headline = (winner.Id, split) switch
            {
                (_, { Ike: 0, Ikze: 0 }) => "No wrapper contribution room; use brokerage",
                (Ike, _) => "Open IKE",
                (Ikze, _) when winner.Years.Any(y => y.RefundToIke > 0) => "Open IKZE; use IKE for refunds only",
                (Ikze, _) => "Open IKZE",
                _ => $"Both: IKZE {Pln(split.Ikze)} + IKE {Pln(split.Ike)} per year"
            };
            var first = winner.Years[0];
            var last = winner.Years[^1];
            var firstYearRefundRate = split.Ikze > 0 ? first.Refund / split.Ikze : 0;
            var regime = Linear ? $"linear PIT rate {Rate(c.PitLinearRate)}"
                : $"scale PIT rates {Rate(c.PitLowerRate)} / {Rate(c.PitUpperRate)}";
            return new(mode, winner.Id, split, winner.Net, winner.VsBrokerage, headline,
                [
                    $"Year-one taxable income {Pln(first.TaxableIncome)} ({regime}); modeled refund {Pln(first.Refund)} ({Rate(firstYearRefundRate)} of IKZE contribution).",
                    $"Yearly limits: IKE {Pln(c.IkeLimit)}, IKZE {Pln(IkzeLimit)}; {Pln(split.Brokerage)} of the budget goes to brokerage.",
                    $"Qualified IKZE exit tax is {Rate(c.IkzeExitRate)} of the balance; modeled exit taxes at age {last.Age}: IKE {Pln(last.IkeExitTax)}, IKZE {Pln(last.IkzeExitTax)}.",
                    $"Liquidity: IKE qualification at age {IkeAge}, IKZE at age {IkzeAge}, each after {RequiredYears} contribution years in this model. Early IKE exit taxes gains; early IKZE exit uses the PIT scale."
                ]);
        }
    }

    private static string Pln(decimal amount) => amount.ToString("N0", CultureInfo.InvariantCulture) + " PLN";
    private static string Rate(decimal rate) => rate.ToString("0.#%", CultureInfo.InvariantCulture);
}
