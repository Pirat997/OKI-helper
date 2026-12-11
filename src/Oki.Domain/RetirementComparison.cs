using System.Globalization;
using Oki.Domain.Portfolio;

namespace Oki.Domain;

public enum EmploymentType { Employment, SelfEmployedScale, SelfEmployedLinear }

/// <summary>Monthly figures in PLN; rates are fractions. Caps are yearly and default to the legal limits.</summary>
public record ComparisonInput(int CurrentAge, int RetirementAge, decimal MonthlyGrossSalary,
    decimal MonthlyContribution, decimal ExpectedReturn, EmploymentType EmploymentType,
    decimal? IkeYearlyCap = null, decimal? IkzeYearlyCap = null);

/// <param name="Account">IKE, IKZE, OKI or Brokerage (taxable remainder).</param>
/// <param name="Growth">Gross value before any tax minus contributions and IKZE refunds, so that
/// FinalNet = Contributions + TaxBenefit + Growth - Taxes.</param>
/// <param name="ExitTax">Exit tax actually due at the horizon; ExitTaxIfQualified is the tax on the same balance
/// under qualified-exit rules, and EarlyExitPenalty is their difference (0 when qualified).</param>
public record ComponentMetrics(string Account, decimal YearlyAmount, decimal Contributions, decimal TaxBenefit,
    decimal TaxSavedVsBrokerage, decimal Growth, decimal Taxes, decimal FinalNet, double? EffectiveReturn,
    bool Qualified, int? QualifiesAtAge, decimal ExitTax, decimal ExitTaxIfQualified, decimal EarlyExitPenalty);

public record StrategyHorizon(int Years, int ExitAge, decimal Contributions, decimal TaxBenefit,
    decimal TaxSavedVsBrokerage, decimal Growth, decimal Taxes, decimal FinalNet, double? EffectiveReturn,
    int Rank, IReadOnlyList<ComponentMetrics> Components);

public record YearlyAllocation(string Account, decimal YearlyAmount);

/// <summary>Year labels the contribution year (as in <see cref="ProjectionYear"/>); Age is the exit age.</summary>
public record YearlyPoint(int Year, int Age, decimal Contributions, decimal Net);

/// <param name="Accounts">Wrappers named by the strategy; YearlySplit lists only the accounts that receive money.</param>
/// <param name="FillOrder">"IKZE first" or "IKE first" when the choice mattered, otherwise null.</param>
public record StrategyResult(string Id, IReadOnlyList<string> Accounts, IReadOnlyList<YearlyAllocation> YearlySplit,
    string? FillOrder, IReadOnlyList<StrategyHorizon> Horizons, IReadOnlyList<YearlyPoint> Series);

public record RankedStrategy(string Id, int Rank, decimal FinalNet);

/// <param name="Versus">second, third, bestSingle or brokerage.</param>
public record ExplanationDelta(string Versus, string StrategyId, decimal Difference, decimal? DifferencePercent);

public record HorizonExplanation(string Headline, IReadOnlyList<YearlyAllocation> YearlySplit,
    IReadOnlyList<ExplanationDelta> Deltas, IReadOnlyList<string> Factors, IReadOnlyList<string> EarlyWithdrawalNotes,
    IReadOnlyList<string> Lines);

public record HorizonRanking(int Years, int ExitAge, string BestId, string BestSingleId, decimal BrokerageFinalNet,
    IReadOnlyList<RankedStrategy> Ranking, HorizonExplanation Explanation);

public record EarlyExitScenario(string Account, int Years, int ExitAge, decimal YearlyAmount, bool Qualified,
    int? QualifiesAtAge, decimal ExitTax, decimal ExitTaxIfQualified, decimal EarlyExitPenalty);

public record SensitivityValue(string Id, decimal FinalNet);
public record SensitivityRate(decimal Rate, bool IsRequested, string WinnerId, IReadOnlyList<SensitivityValue> Values);

public record ComparisonAssumptions(int TaxYear, EmploymentType EmploymentType, decimal YearlyTotal,
    decimal IkeYearlyCap, decimal IkzeYearlyCap, decimal IkeLimit, decimal IkzeLimit, decimal OkiLimit,
    decimal OkiTaxRate, decimal PitAllowance, decimal PitThreshold, decimal PitLowerRate, decimal PitUpperRate,
    decimal PitLinearRate, decimal BelkaRate, decimal IkzeExitRate, IReadOnlyList<string> Notes);

public record ComparisonResult(string EngineVersion, ComparisonAssumptions Assumptions, IReadOnlyList<int> Horizons,
    string RecommendedId, string BestSingleId, IReadOnlyList<StrategyResult> Strategies,
    IReadOnlyList<HorizonRanking> Rankings, IReadOnlyList<EarlyExitScenario> EarlyExit,
    IReadOnlyList<SensitivityRate> Sensitivity);

/// <summary>Compares the seven IKE/IKZE/OKI strategies for one yearly amount. Every strategy is a sum of independent
/// <see cref="RetirementProjection"/> runs (one per funded wrapper) plus a taxable brokerage for any remainder.
/// Deterministic nominal PLN: no inflation, contribution growth, prior years or randomness. Exiting at an earlier
/// horizon equals the first N years of the full run because payments and qualification do not depend on the horizon.</summary>
public static class RetirementComparison
{
    public const string Version = "retirement-comparison-v1";
    public const int FirstOkiYear = 2027;
    private const decimal TieTolerance = 1m;
    private static readonly decimal[] SensitivityRates = [0.04m, 0.07m, 0.10m];
    private static readonly int[] FixedHorizons = [5, 10, 15];

    private const string BrokerageAccount = "Brokerage";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private sealed record Spec(string Id, bool Ike, bool Ikze, bool Oki)
    {
        public IEnumerable<RetirementWrapper> Wrappers()
        {
            if (Ike) yield return RetirementWrapper.IKE;
            if (Ikze) yield return RetirementWrapper.IKZE;
            if (Oki) yield return RetirementWrapper.OKI;
        }
    }

    private static readonly Spec[] Specs =
    [
        new("IKE", true, false, false), new("IKZE", false, true, false), new("OKI", false, false, true),
        new("IKE+OKI", true, false, true), new("IKZE+OKI", false, true, true), new("IKE+IKZE", true, true, false),
        new("IKE+IKZE+OKI", true, true, true)
    ];

    private sealed record Plan(Spec Spec, decimal Ike, decimal Ikze, decimal Oki, decimal Brokerage, string? FillOrder)
    {
        public decimal Amount(RetirementWrapper w) => w switch
        {
            RetirementWrapper.IKE => Ike, RetirementWrapper.IKZE => Ikze, _ => Oki
        };

        public IEnumerable<RetirementWrapper> Funded() => Spec.Wrappers().Where(w => Amount(w) > 0);
        public IReadOnlyList<YearlyAllocation> Split()
        {
            var split = Funded().Select(w => new YearlyAllocation(w.ToString(), Amount(w))).ToList();
            if (Brokerage > 0) split.Add(new(BrokerageAccount, Brokerage));
            return split;
        }
    }

    public static int StartYear(DateOnly today) => Math.Max(today.Year, FirstOkiYear);

    public static decimal IkzeLimit(EmploymentType type, TaxYearConfig config) =>
        type == EmploymentType.Employment ? config.IkzeLimit : config.IkzeSelfEmployedLimit;

    /// <summary>Field errors keyed by camelCase input name. Cap limits are checked only when a config is supplied.</summary>
    public static Dictionary<string, string[]> Validate(ComparisonInput input, TaxYearConfig? config)
    {
        var errors = new Dictionary<string, string[]>();
        if (input.CurrentAge is < 18 or > 100) errors["currentAge"] = ["Current age must be between 18 and 100."];
        if (input.RetirementAge <= input.CurrentAge || input.RetirementAge > 100)
            errors["retirementAge"] = ["Retirement age must be above the current age and at most 100."];
        if (input.MonthlyGrossSalary < 0)
            errors["monthlyGrossSalary"] = ["Monthly gross salary must not be negative."];
        if (input.MonthlyContribution <= 0)
            errors["monthlyContribution"] = ["Monthly contribution must be above 0."];
        if (input.ExpectedReturn is < -0.10m or > 0.20m)
            errors["expectedReturn"] = ["Expected return must be a fraction between -0.10 and 0.20."];
        if (!Enum.IsDefined(input.EmploymentType))
            errors["employmentType"] = ["Choose Employment, SelfEmployedScale or SelfEmployedLinear."];
        if (config is not null && config.Year < FirstOkiYear)
            errors["taxYear"] = [$"The comparison needs a tax year of {FirstOkiYear} or later."];
        CheckCap("ikeYearlyCap", input.IkeYearlyCap, config?.IkeLimit);
        CheckCap("ikzeYearlyCap", input.IkzeYearlyCap,
            config is null || !Enum.IsDefined(input.EmploymentType) ? null : IkzeLimit(input.EmploymentType, config));
        return errors;

        void CheckCap(string key, decimal? cap, decimal? limit)
        {
            if (cap is null) return;
            if (cap < 0 || (limit is not null && cap > limit))
                errors[key] = [limit is null ? "Cap must not be negative."
                    : $"Cap must be between 0 and the legal limit of {limit.Value.ToString("N0", Inv)} PLN."];
        }
    }

    public static ComparisonResult Calculate(ComparisonInput input, TaxYearConfig config)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(config);
        var errors = Validate(input, config);
        if (errors.Count != 0)
            throw new ArgumentException(string.Join(" ", errors.Values.SelectMany(v => v)), nameof(input));
        try
        {
            return Build(input, config);
        }
        catch (ArithmeticException ex)
        {
            throw new ArgumentException("Comparison exceeds decimal calculation range.", nameof(input), ex);
        }
    }

    private static ComparisonResult Build(ComparisonInput input, TaxYearConfig config)
    {
        var calc = new Calc(input, config, input.ExpectedReturn);
        int retirement = calc.Years;
        var horizons = FixedHorizons.Where(h => h < retirement).Append(retirement).ToList();
        var plans = Specs.Select(calc.Choose).ToList();

        var rankings = new List<HorizonRanking>();
        var rankByHorizon = new Dictionary<int, List<int>>();
        foreach (var h in horizons)
        {
            var order = calc.Rank(plans, h);
            rankByHorizon[h] = order;
        }

        var strategies = new List<StrategyResult>();
        for (int s = 0; s < plans.Count; s++)
        {
            var plan = plans[s];
            var hs = horizons.Select(h => calc.Horizon(plan, h, rankByHorizon[h].IndexOf(s) + 1)).ToList();
            var series = Enumerable.Range(1, retirement)
                .Select(n => new YearlyPoint(config.Year + n - 1, input.CurrentAge + n, calc.Total * n, calc.NetAt(plan, n))).ToList();
            strategies.Add(new(plan.Spec.Id, plan.Spec.Wrappers().Select(w => w.ToString()).ToList(), plan.Split(),
                plan.FillOrder, hs, series));
        }

        var early = new List<EarlyExitScenario>();
        foreach (var h in horizons)
            foreach (var w in Enum.GetValues<RetirementWrapper>())
                early.Add(calc.EarlyExit(plans[Array.FindIndex(Specs, x => x.Id == w.ToString())], w, h));

        foreach (var h in horizons)
        {
            var order = rankByHorizon[h];
            var ranked = order.Select((idx, i) => new RankedStrategy(plans[idx].Spec.Id, i + 1, calc.NetAt(plans[idx], h))).ToList();
            var singles = calc.Rank(plans, h, [0, 1, 2]);
            rankings.Add(new(h, input.CurrentAge + h, ranked[0].Id, plans[singles[0]].Spec.Id,
                calc.BrokerageNet(calc.Total, h), ranked,
                calc.Explain(plans, h, order, singles[0], rankByHorizon, horizons)));
        }

        var sensitivity = new List<SensitivityRate>();
        var rates = SensitivityRates.Contains(input.ExpectedReturn)
            ? SensitivityRates : SensitivityRates.Append(input.ExpectedReturn).Order().ToArray();
        foreach (var rate in rates)
        {
            var c = rate == input.ExpectedReturn ? calc : new Calc(input, config, rate);
            var rp = rate == input.ExpectedReturn ? plans : Specs.Select(c.Choose).ToList();
            var order = c.Rank(rp, retirement);
            sensitivity.Add(new(rate, rate == input.ExpectedReturn, rp[order[0]].Spec.Id,
                rp.Select(p => new SensitivityValue(p.Spec.Id, c.NetAt(p, retirement))).ToList()));
        }

        var best = rankings[^1];
        return new(Version, calc.Assumptions(), horizons, best.BestId, best.BestSingleId, strategies, rankings, early, sensitivity);
    }

    private sealed class Calc
    {
        private readonly ComparisonInput _in;
        private readonly TaxYearConfig _c;
        private readonly decimal _rate;
        private readonly Dictionary<(RetirementWrapper, decimal), ProjectionResult> _runs = [];
        private readonly Dictionary<decimal, decimal[]> _brokerage = [];

        public Calc(ComparisonInput input, TaxYearConfig config, decimal rate)
        {
            _in = input; _c = config; _rate = rate;
            Total = input.MonthlyContribution * 12;
        }

        public int Years => _in.RetirementAge - _in.CurrentAge;
        public decimal Total { get; }
        private decimal IkeCap => _in.IkeYearlyCap ?? _c.IkeLimit;
        private decimal IkzeCap => _in.IkzeYearlyCap ?? IkzeLimit(_in.EmploymentType, _c);

        private ProjectionResult Run(RetirementWrapper w, decimal amount)
        {
            if (_runs.TryGetValue((w, amount), out var cached)) return cached;
            var result = RetirementProjection.Calculate(w, new ProjectionInput(_c.Year, _in.CurrentAge, _in.RetirementAge,
                amount, _rate, 0m, 0m, _in.MonthlyGrossSalary * 12,
                SelfEmployed: _in.EmploymentType != EmploymentType.Employment,
                LinearTax: _in.EmploymentType == EmploymentType.SelfEmployedLinear), _c);
            return _runs[(w, amount)] = result;
        }

        private decimal[] BrokerageBalances(decimal amount)
        {
            if (_brokerage.TryGetValue(amount, out var cached)) return cached;
            var balances = new decimal[Years];
            decimal balance = 0;
            for (int i = 0; i < Years; i++) balances[i] = balance = (balance + amount) * (1 + _rate);
            return _brokerage[amount] = balances;
        }

        public decimal BrokerageNet(decimal amount, int n)
        {
            if (amount == 0) return 0;
            var balance = BrokerageBalances(amount)[n - 1];
            return balance - BrokerageTax(balance, amount * n);
        }

        private decimal BrokerageTax(decimal value, decimal basis) => Math.Max(0, value - basis) * _c.BelkaRate;

        private Plan Allocate(Spec spec, bool ikzeFirst, string? fillOrder)
        {
            decimal remaining = Total, ike = 0, ikze = 0;
            void TakeIke() { if (spec.Ike) { ike = Math.Min(remaining, IkeCap); remaining -= ike; } }
            void TakeIkze() { if (spec.Ikze) { ikze = Math.Min(remaining, IkzeCap); remaining -= ikze; } }
            if (ikzeFirst) { TakeIkze(); TakeIke(); } else { TakeIke(); TakeIkze(); }
            return new(spec, ike, ikze, spec.Oki ? remaining : 0, spec.Oki ? 0 : remaining, fillOrder);
        }

        public Plan Choose(Spec spec)
        {
            var ikzeFirst = Allocate(spec, true, null);
            if (!(spec.Ike && spec.Ikze) || Total >= IkeCap + IkzeCap) return ikzeFirst;
            // Total below the caps' sum: the fill order decides the split, so keep the better one.
            var ikeFirst = Allocate(spec, false, "IKE first");
            ikzeFirst = ikzeFirst with { FillOrder = "IKZE first" };
            if (ikeFirst.Ike == ikzeFirst.Ike && ikeFirst.Ikze == ikzeFirst.Ikze) return ikzeFirst with { FillOrder = null };
            return NetAt(ikeFirst, Years) > NetAt(ikzeFirst, Years) ? ikeFirst : ikzeFirst;
        }

        public decimal NetAt(Plan plan, int n) =>
            plan.Funded().Sum(w => Run(w, plan.Amount(w)).Years[n - 1].Net) + BrokerageNet(plan.Brokerage, n);

        // Strategy order within a tolerance group: fewer funded accounts, then IKZE, IKE, OKI.
        private static readonly RetirementWrapper[] Priority = [RetirementWrapper.IKZE, RetirementWrapper.IKE, RetirementWrapper.OKI];

        public List<int> Rank(IReadOnlyList<Plan> plans, int n, IEnumerable<int>? only = null)
        {
            var items = (only ?? Enumerable.Range(0, plans.Count)).Select(i => (Idx: i, Net: NetAt(plans[i], n)))
                .OrderByDescending(x => x.Net).ThenBy(x => x.Idx).ToList();
            var result = new List<int>();
            for (int i = 0; i < items.Count;)
            {
                var leader = items[i].Net;
                var group = new List<(int Idx, decimal Net)>();
                for (; i < items.Count && leader - items[i].Net < TieTolerance; i++) group.Add(items[i]);
                group.Sort((a, b) => TieBreak(plans[a.Idx], a.Idx, plans[b.Idx], b.Idx));
                result.AddRange(group.Select(g => g.Idx));
            }
            return result;
        }

        private static int TieBreak(Plan a, int ai, Plan b, int bi)
        {
            var fa = a.Funded().Select(w => Array.IndexOf(Priority, w)).Order().ToList();
            var fb = b.Funded().Select(w => Array.IndexOf(Priority, w)).Order().ToList();
            if (fa.Count != fb.Count) return fa.Count.CompareTo(fb.Count);
            for (int i = 0; i < fa.Count; i++)
                if (fa[i] != fb[i]) return fa[i].CompareTo(fb[i]);
            // Degenerate ties (unfunded wrappers): fall back to the strategy's named accounts.
            var sa = a.Spec.Wrappers().Select(w => Array.IndexOf(Priority, w)).Order().ToList();
            var sb = b.Spec.Wrappers().Select(w => Array.IndexOf(Priority, w)).Order().ToList();
            if (sa.Count != sb.Count) return sa.Count.CompareTo(sb.Count);
            for (int i = 0; i < sa.Count; i++)
                if (sa[i] != sb[i]) return sa[i].CompareTo(sb[i]);
            return ai.CompareTo(bi);
        }

        private static double? Xirr(int startYear, IReadOnlyList<decimal> yearlyContributions, int n, decimal finalNet)
        {
            if (finalNet <= 0 || yearlyContributions.All(c => c <= 0)) return null;
            var flows = yearlyContributions.Take(n).Select((c, i) => new CashFlow(new DateOnly(startYear + i, 1, 1), -c))
                .Where(f => f.Amount != 0).Append(new CashFlow(new DateOnly(startYear + n, 1, 1), finalNet)).ToList();
            return XirrCalculator.Calculate(flows);
        }

        private ComponentMetrics WrapperMetrics(RetirementWrapper w, decimal amount, int n)
        {
            var rows = Run(w, amount).Years;
            var row = rows[n - 1];
            var contributions = rows.Take(n).Sum(r => r.Contribution);
            var refunds = rows.Take(n).Sum(r => r.Refund);
            var assetTax = rows.Take(n).Sum(r => r.AssetTax);
            var sidecarTax = BrokerageTax(row.RefundBalance, refunds);
            // Net = Balance - exit tax + RefundBalance - sidecar tax, so the exit tax is recoverable.
            var exitTax = row.Balance + row.RefundBalance - sidecarTax - row.Net;
            var ifQualified = w == RetirementWrapper.IKZE ? row.Balance * _c.IkzeExitRate : 0m;
            var taxes = exitTax + assetTax + sidecarTax;
            int? qualifiesAt = rows.FirstOrDefault(r => r.QualifiedExit && r.Age < _in.RetirementAge)?.Age;
            return new(w.ToString(), amount, contributions, refunds, row.Net - row.BrokerageNet,
                row.Net + taxes - contributions - refunds, taxes, row.Net,
                Xirr(_c.Year, rows.Select(r => r.Contribution).ToList(), n, row.Net),
                row.QualifiedExit, qualifiesAt, exitTax, row.QualifiedExit ? exitTax : ifQualified,
                row.QualifiedExit ? 0 : exitTax - ifQualified);
        }

        private ComponentMetrics BrokerageMetrics(decimal amount, int n)
        {
            var net = BrokerageNet(amount, n);
            var contributions = amount * n;
            var tax = BrokerageTax(BrokerageBalances(amount)[n - 1], contributions);
            return new(BrokerageAccount, amount, contributions, 0, 0, net + tax - contributions, tax, net,
                Xirr(_c.Year, Enumerable.Repeat(amount, n).ToList(), n, net), true, null, 0, 0, 0);
        }

        public StrategyHorizon Horizon(Plan plan, int n, int rank)
        {
            var parts = plan.Funded().Select(w => WrapperMetrics(w, plan.Amount(w), n)).ToList();
            if (plan.Brokerage > 0) parts.Add(BrokerageMetrics(plan.Brokerage, n));
            var contributions = parts.Sum(p => p.Contributions);
            var benefit = parts.Sum(p => p.TaxBenefit);
            var taxes = parts.Sum(p => p.Taxes);
            var net = parts.Sum(p => p.FinalNet);
            return new(n, _in.CurrentAge + n, contributions, benefit, net - BrokerageNet(Total, n),
                net + taxes - contributions - benefit, taxes, net,
                Xirr(_c.Year, Enumerable.Repeat(Total, n).ToList(), n, net), rank, parts);
        }

        public EarlyExitScenario EarlyExit(Plan single, RetirementWrapper w, int n)
        {
            var amount = single.Amount(w);
            // Qualification depends on ages and paid years only, so an unfunded wrapper is probed with a token amount.
            var rows = Run(w, amount > 0 ? amount : 1m).Years;
            var qualified = rows[n - 1].QualifiedExit;
            int? at = rows.FirstOrDefault(r => r.QualifiedExit && r.Age < _in.RetirementAge)?.Age;
            var m = amount > 0 ? WrapperMetrics(w, amount, n) : null;
            return new(w.ToString(), n, _in.CurrentAge + n, amount, qualified, at,
                m?.ExitTax ?? 0, m?.ExitTaxIfQualified ?? 0, m?.EarlyExitPenalty ?? 0);
        }

        public ComparisonAssumptions Assumptions()
        {
            var year = _c.Year;
            string[] notes =
            [
                "Deterministic nominal PLN: inflation and contribution growth are zero, there is no Monte Carlo and no prior contribution years.",
                "Every strategy invests the same yearly total (monthly contribution x 12), paid at the start of each year; returns compound yearly.",
                "Gross salary is monthly gross x 12 and proxies taxable income; health contributions, ZUS and other reliefs are ignored.",
                "The IKZE refund is reinvested in a taxable account (Belka tax on its gains).",
                _in.EmploymentType == EmploymentType.SelfEmployedLinear
                    ? "Linear tax: the IKZE refund is the linear rate times the contribution; an early IKZE withdrawal is taxed on the PIT scale on its own, not added to business income."
                    : "IKZE refund follows the PIT scale; an early IKZE withdrawal is added to the year's income.",
                $"Limits and rates are taken from the {year} tax configuration and may be carried forward from earlier years; verify them.",
                "OKI rules and its asset tax are provisional and not yet legally confirmed; verify them.",
                "This is an illustration, not financial advice."
            ];
            return new(year, _in.EmploymentType, Total, IkeCap, IkzeCap, _c.IkeLimit, IkzeLimit(_in.EmploymentType, _c),
                _c.OkiLimit, _c.OkiTaxRate, _c.PitAllowance, _c.PitThreshold, _c.PitLowerRate, _c.PitUpperRate,
                _c.PitLinearRate, _c.BelkaRate, _c.IkzeExitRate, notes);
        }

        private static string Pln(decimal v) => v.ToString("N0", Inv) + " PLN";
        private static decimal? Pct(decimal diff, decimal other) => other > 0 ? Math.Round(diff / other * 100, 1) : null;

        private static string Split(Plan p) => string.Join(" + ", p.Split().Select(a => $"{a.Account} {a.YearlyAmount.ToString("N0", Inv)}"))
            + " PLN/year";

        public HorizonExplanation Explain(IReadOnlyList<Plan> plans, int n, List<int> order, int bestSingle,
            Dictionary<int, List<int>> rankByHorizon, IReadOnlyList<int> horizons)
        {
            var win = plans[order[0]];
            var winNet = NetAt(win, n);
            var deltas = new List<ExplanationDelta>();
            void Delta(string versus, int idx)
            {
                var other = NetAt(plans[idx], n);
                deltas.Add(new(versus, plans[idx].Spec.Id, winNet - other, Pct(winNet - other, other)));
            }
            if (order.Count > 1) Delta("second", order[1]);
            if (order.Count > 2) Delta("third", order[2]);
            if (bestSingle != order[0]) Delta("bestSingle", bestSingle);
            var brokerage = BrokerageNet(Total, n);
            deltas.Add(new("brokerage", BrokerageAccount, winNet - brokerage, Pct(winNet - brokerage, brokerage)));

            var lines = new List<string>
            {
                $"{win.Spec.Id} ranks first after {n} years (age {_in.CurrentAge + n}) with {Pln(winNet)} after tax.",
                $"Yearly split: {Split(win)}."
            };
            foreach (var d in deltas)
            {
                var pct = d.DifferencePercent is { } p ? $" ({p.ToString("0.0", Inv)}%)" : "";
                var target = d.Versus switch
                {
                    "second" => $"the runner-up {d.StrategyId}",
                    "third" => $"third place {d.StrategyId}",
                    "bestSingle" => $"the best single account {d.StrategyId}",
                    _ => "the same money in a plain brokerage account"
                };
                lines.Add($"{(d.Difference >= 0 ? "+" : "-")}{Pln(Math.Abs(d.Difference))}{pct} versus {target}.");
            }
            if (bestSingle == order[0]) lines.Add("It is also the best single account.");

            var factors = Factors(win, n);
            var notes = new List<string>();
            if (n == Years)
            {
                foreach (var h in horizons.Where(h => h < n))
                {
                    var hWinIdx = rankByHorizon[h][0];
                    if (hWinIdx == order[0]) continue;
                    var hWin = plans[hWinIdx];
                    var gap = NetAt(hWin, h) - NetAt(win, h);
                    var costs = win.Funded().Select(w => WrapperMetrics(w, win.Amount(w), h))
                        .Where(m => m.EarlyExitPenalty > 0).ToList();
                    var because = costs.Count == 0 ? "" : " because " + string.Join(" and ",
                        costs.Select(m => $"an early {m.Account} withdrawal costs {Pln(m.EarlyExitPenalty)}"));
                    notes.Add($"{win.Spec.Id} wins at retirement, but after {h} years {hWin.Spec.Id} is better by {Pln(gap)}{because}.");
                }
                lines.AddRange(notes);
            }
            return new(lines[0], win.Split(), deltas, factors, notes, lines);
        }

        private List<string> Factors(Plan win, int n)
        {
            var factors = new List<string>();
            var parts = win.Funded().Select(w => (W: w, M: WrapperMetrics(w, win.Amount(w), n))).ToList();
            if (parts.FirstOrDefault(p => p.W == RetirementWrapper.IKZE) is { M: { } z })
            {
                var first = Run(RetirementWrapper.IKZE, win.Ikze).FirstYearRefund;
                factors.Add($"IKZE refund: {Pln(first)} in the first year ({(first / win.Ikze * 100).ToString("0.#", Inv)}% of the contribution), {Pln(z.TaxBenefit)} over {n} years.");
            }
            foreach (var (_, m) in parts.Where(p => !p.M.Qualified))
            {
                var at = m.QualifiesAtAge is { } a ? $"qualifies from age {a}" : "does not qualify before retirement";
                var effect = m.EarlyExitPenalty >= 0 ? $"the early exit costs {Pln(m.EarlyExitPenalty)} more tax" : $"the early exit is taxed {Pln(-m.EarlyExitPenalty)} less than a qualified exit";
                factors.Add($"{m.Account} is not qualified at age {_in.CurrentAge + n} ({at}); {effect}.");
            }
            var wrapperTotal = win.Ike + win.Ikze;
            var remainder = win.Oki + win.Brokerage;
            if (wrapperTotal > 0 && remainder > 0 && (win.Brokerage > 0 || win.Spec.Oki))
                factors.Add($"Yearly caps: IKE/IKZE take {Pln(wrapperTotal)} a year; the remaining {Pln(remainder)} goes to {(win.Spec.Oki ? "OKI" : "a taxable brokerage account")}.");
            if (parts.FirstOrDefault(p => p.W == RetirementWrapper.OKI) is { M: { } o } && o.Taxes > 0)
                factors.Add($"OKI asset tax: {Pln(o.Taxes)} over {n} years on the balance above the {Pln(_c.OkiLimit)} exemption.");
            return factors.Take(3).ToList();
        }
    }
}
