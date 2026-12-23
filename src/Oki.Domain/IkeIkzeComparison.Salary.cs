namespace Oki.Domain;

public static partial class IkeIkzeComparison
{
    private sealed partial class Model
    {
        // Keep inverse-tax knots finer than the net equality tolerance, even with many years of refunds.
        private const decimal IncomeResolution = 0.000000000001m;
        private const decimal NetTolerance = 0.000001m;

        public ComparisonSalarySensitivity SalarySensitivity()
        {
            var maxAllowed = Employment ? MaxMonthlyGrossSalary : MaxYearlyTaxableIncome;
            var step = Employment ? 1_000m : 12_000m;
            var ageGroups = Enumerable.Range(p.CurrentAge, Horizon)
                .GroupBy(age => YoungRelief && age < 26).Select(g => (From: g.First(), To: g.Last())).ToArray();
            var thresholds = new List<ComparisonSalaryThreshold>();
            foreach (var (from, to) in ageGroups)
            {
                if (!Linear)
                {
                    AddPIT("Allowance", c.PitAllowance);
                    AddPIT("UpperBracket", c.PitThreshold);
                }
                if (Employment && c.ZusAnnualCap is > 0 and <= MaxYearlyTaxableIncome)
                    AddGross("ZusCap", c.ZusAnnualCap);
                if (Employment && YoungRelief && from < 26 && c.YoungReliefLimit is > 0 and <= MaxYearlyTaxableIncome)
                    AddGross("YoungReliefLimit", c.YoungReliefLimit);

                void AddPIT(string kind, decimal taxable)
                {
                    if (IncomeForTaxable(taxable, from, maxAllowed) is decimal income)
                        thresholds.Add(new(kind, income, taxable, from, to));
                }
                void AddGross(string kind, decimal annualGross)
                {
                    var income = annualGross / 12;
                    thresholds.Add(new(kind, income, Taxable(income, from), from, to));
                }
            }

            var largestThreshold = thresholds.Select(t => t.Income).DefaultIfEmpty().Max();
            var max = Math.Min(maxAllowed, Math.Ceiling(Math.Max(30 * step, Math.Max(1.25m * InputIncome,
                largestThreshold + 2 * step)) / step) * step);
            var marks = thresholds.Where(t => t.Income <= max).OrderBy(t => t.Income).ThenBy(t => t.FromAge).ToArray();

            var ike = SingleIke;
            var ikze = SingleIkze;
            var (ikzeFirst, ikeFirst) = BothAllocations(ike, ikze);
            var rate = p.ExpectedReturn;
            var knots = new SortedSet<decimal>(marks.Select(t => t.Income)) { 0, max };
            AddPlanKnots(knots, ikze);
            var recommendationKnots = new SortedSet<decimal>(knots);
            AddPlanKnots(recommendationKnots, ikzeFirst);
            AddPlanKnots(recommendationKnots, ikeFirst);

            void AddPlanKnots(SortedSet<decimal> destination, Allocation plan)
            {
                var amount = plan.Split.Ikze;
                var taxableTargets = new List<decimal> { 0 };
                if (Linear)
                    taxableTargets.Add(amount);
                else
                {
                    var lowest = Math.Min(c.PitAllowance, MaxYearlyTaxableIncome);
                    var upper = Math.Min(c.PitThreshold, MaxYearlyTaxableIncome);
                    taxableTargets.AddRange([lowest, upper, lowest + amount, upper + amount]);
                }
                // In the refund-to-IKE mode, budget contributions have first claim on the IKE limit.
                var refundRoom = c.IkeLimit - plan.Split.Ike;
                if (Horizon > 1 && refundRoom > 0 && Refund(MaxYearlyTaxableIncome) > refundRoom)
                    taxableTargets.Add(FirstAbove(0, MaxYearlyTaxableIncome, t => Refund(t) > refundRoom));
                foreach (var (from, _) in ageGroups)
                    AddKnots(from, taxableTargets);

                // Exit can be the first tax year without young relief. Include both PIT kinks.
                if (!Linear && amount > 0 && (p.RetirementAge < IkzeAge || Horizon < RequiredYears))
                {
                    var terminalIkze = 0m;
                    for (int i = 0; i < Horizon; i++) terminalIkze = (terminalIkze + amount) * (1 + rate);
                    AddKnots(p.RetirementAge, [0, c.PitAllowance, c.PitThreshold,
                        c.PitAllowance - terminalIkze, c.PitThreshold - terminalIkze]);
                }

                decimal Refund(decimal taxable) => PolishIncomeTax.MarginalRefund(taxable, amount, Linear, c);
                void AddKnots(int age, IEnumerable<decimal> targets)
                {
                    foreach (var target in targets.Distinct())
                        if (IncomeForTaxable(target, age, max) is decimal income) destination.Add(income);
                }
            }

            var chartSamples = new SortedSet<decimal>(knots) { InputIncome };
            for (int i = 1; i < 60; i++) chartSamples.Add(max * i / 60);
            var ikeNet = Run(ike, Brokerage, rate, InputIncome, Horizon); // Independent of income.
            var brokerageNet = Run(Allocate(Brokerage, 0, 0), Brokerage, rate, InputIncome, Horizon);
            var zusCap = YoungRelief ? c.ZusAnnualCap / 12 : decimal.MaxValue;
            var splits = new[] { ike, ikze, ikzeFirst, ikeFirst }.DistinctBy(x => x.Split).ToArray();
            var modes = RefundModes.Select(mode =>
            {
                var modeKnots = knots;
                var modeRecommendationKnots = recommendationKnots;
                var modeChartSamples = chartSamples;
                if (mode == Ikze)
                {
                    modeKnots = new(knots);
                    modeChartSamples = new(chartSamples);
                    AddIkzeFeedbackKnots(modeKnots, ikze, max, modeChartSamples);
                    modeRecommendationKnots = new(recommendationKnots);
                    modeRecommendationKnots.UnionWith(modeKnots);
                    foreach (var plan in splits.Where(x => x.Split != ikze.Split))
                        AddIkzeFeedbackKnots(modeRecommendationKnots, plan, max);
                }
                var cache = new Dictionary<(ComparisonSplit, decimal), (decimal Net, bool UsesRefundIke)>();
                (decimal Net, bool UsesRefundIke) At(Allocation plan, decimal income)
                {
                    if (plan.Split == ike.Split) return (ikeNet, false);
                    var key = (plan.Split, income);
                    if (!cache.TryGetValue(key, out var result))
                        cache[key] = result = Project(plan, mode, rate, income, Horizon);
                    return result;
                }

                // Refund-only IKE needs six model years to fund five deposits. At a qualifying age,
                // the last five funded refunds are from adult years, so qualification cannot
                // change with income unless the entire refund-funded balance goes to zero.
                var (breakEven, extraPoints) = FindBreakEven(modeKnots, x => At(ikze, x).Net - ikeNet, zusCap);
                var points = modeChartSamples.Concat(extraPoints).Distinct().Order().Select(income =>
                {
                    var net = At(ikze, income).Net;
                    var delta = net - ikeNet;
                    return new ComparisonSalaryPoint(income, ikeNet, net, delta, Percent(delta, ikeNet));
                }).ToArray();

                var bands = ikze.Split.Ikze == 0 ? [] : RecommendationBands();
                return new ComparisonSalaryMode(mode, points, breakEven, bands);

                IReadOnlyList<ComparisonBreakEvenBand> RecommendationBands()
                {
                    var cuts = new SortedSet<decimal>(modeRecommendationKnots);
                    // The recommendation is constant between fill-order, wrapper-tolerance and
                    // brokerage thresholds (wrapper counts can only change at a refund knot).
                    if (ikzeFirst.Split != ikeFirst.Split)
                        FindTransitions(modeRecommendationKnots, cuts, x => At(ikzeFirst, x).Net - At(ikeFirst, x).Net,
                            zusCap, [0m]);
                    for (int i = 0; i < splits.Length; i++)
                    {
                        var a = splits[i];
                        if (a.Split.Ikze > 0)
                            FindTransitions(modeRecommendationKnots, cuts, x => At(a, x).Net - brokerageNet,
                                zusCap, [MeaningfulAdvantage]);
                        for (int j = i + 1; j < splits.Length; j++)
                        {
                            var b = splits[j];
                            FindTransitions(modeRecommendationKnots, cuts, x => At(a, x).Net - At(b, x).Net,
                                zusCap, [-MeaningfulAdvantage, MeaningfulAdvantage]);
                        }
                    }
                    return CollectBands(cuts, income =>
                    {
                        var both = At(ikeFirst, income).Net > At(ikzeFirst, income).Net ? ikeFirst : ikzeFirst;
                        var winner = SelectWrapper([ike, ikze, both], x => At(x, income).Net,
                            x => WrapperCount(x.Split, At(x, income).UsesRefundIke));
                        return winner.Split.Ikze > 0 && At(winner, income).Net - brokerageNet >= MeaningfulAdvantage;
                    });
                }
            }).ToArray();
            return new(Employment ? "MonthlyGrossSalary" : "YearlyTaxableIncome", 0, max, InputIncome, marks, modes);
        }

        private void AddIkzeFeedbackKnots(SortedSet<decimal> knots, Allocation plan, decimal max,
            SortedSet<decimal>? chartSamples = null)
        {
            var budget = plan.Split.Ikze;
            var room = IkzeLimit - budget;
            if (budget <= 0 || room <= 0 || Horizon == 1) return;
            var factor = 1 + p.ExpectedReturn;
            decimal[] deductionThresholds = Linear ? [0m] : [c.PitAllowance, c.PitThreshold];
            var traces = new Dictionary<decimal, List<(decimal Refund, decimal Balance)>>();

            for (int year = 1; year < Horizon; year++)
            {
                var age = p.CurrentAge + year;
                AddCrossing(x => StateBefore(x, year).Refund, room);
                foreach (var threshold in deductionThresholds)
                    AddCrossing(x => Taxable(x, age) - budget - RefundDepositToIkze(budget, StateBefore(x, year).Refund),
                        threshold);
            }

            if (p.RetirementAge < IkzeAge || Horizon < RequiredYears)
            {
                decimal ExitBase(decimal x) => Linear ? 0 : Taxable(x, p.RetirementAge);
                foreach (var threshold in new[] { c.PitAllowance, c.PitThreshold })
                {
                    AddCrossing(ExitBase, threshold);
                    AddCrossing(x => ExitBase(x) + StateBefore(x, Horizon).Balance, threshold);
                }
            }

            (decimal Refund, decimal Balance) StateBefore(decimal income, int years)
            {
                if (!traces.TryGetValue(income, out var trace))
                    traces[income] = trace = [(0m, 0m)];
                while (trace.Count <= years)
                {
                    var (refund, balance) = trace[^1];
                    var contribution = budget + RefundDepositToIkze(budget, refund);
                    var taxable = Taxable(income, p.CurrentAge + trace.Count - 1);
                    trace.Add((PolishIncomeTax.MarginalRefund(taxable, contribution, Linear, c),
                        (balance + contribution) * factor));
                }
                return trace[years];
            }

            // Taxable income is nondecreasing. As income rises, its increments are unchanged
            // within an age group and no smaller after young relief ends (the exemption net
            // of prorated ZUS grows or stays flat). Thus the prior refund and capped deposit
            // rise by at most the current taxable-income increment: PIT slopes are in [0,1]
            // and nondecreasing. Both taxable minus the deposit and terminal balance plus
            // exit income are monotone, so each new branch boundary can be inverted directly.
            void AddCrossing(Func<decimal, decimal> value, decimal target)
            {
                if (value(0) <= target && value(max) > target)
                {
                    // A long projection can amplify even the tiny error on the wrong side
                    // of a knot. Keep both sides so a flat tie beyond the knot is still found.
                    var (lo, hi) = Bracket(0, max, x => value(x) > target);
                    knots.Add(lo);
                    knots.Add(hi);
                    chartSamples?.Add(lo);
                }
            }
        }

        private decimal? IncomeForTaxable(decimal target, int age, decimal max)
        {
            if (target < 0 || target > Taxable(max, age)) return null;
            if (!Employment) return target;
            if (Taxable(max, age) == target) return max;
            return FirstAbove(0, max, income => Taxable(income, age) > target);
        }

        private static decimal FirstAbove(decimal lo, decimal hi, Func<decimal, bool> above)
            => Bracket(lo, hi, above).Lo;

        private static (decimal Lo, decimal Hi) Bracket(decimal lo, decimal hi, Func<decimal, bool> above)
        {
            while (hi - lo > IncomeResolution)
            {
                var mid = (lo + hi) / 2;
                if (above(mid)) hi = mid;
                else lo = mid;
            }
            return (lo, hi);
        }

        private static void FindTransitions(SortedSet<decimal> knots, SortedSet<decimal> cuts,
            Func<decimal, decimal> difference, decimal zusCap, decimal[] levels)
        {
            var l = knots.Min;
            var left = difference(l);
            foreach (var r in knots.Skip(1))
            {
                var right = difference(r);
                if (SegmentTurn(l, r, left, right, difference, zusCap) is decimal turn)
                {
                    var atTurn = difference(turn);
                    cuts.Add(turn);
                    Check(l, turn, left, atTurn, false);
                    Check(turn, r, atTurn, right, false);
                }
                else Check(l, r, left, right, l < zusCap);
                (l, left) = (r, right);
            }

            void Check(decimal lo, decimal hi, decimal vLo, decimal vHi, bool affine)
            {
                foreach (var level in levels)
                {
                    // At equality the simpler wrapper is no longer eligible for ±one grosz,
                    // brokerage is beaten by one grosz, and the IKZE-first fill wins a tie at 0.
                    bool AtOrPast(decimal v) => level < 0 ? v <= level : v >= level;
                    var atLeft = AtOrPast(vLo);
                    if (atLeft == AtOrPast(vHi)) continue;
                    if (affine)
                    {
                        var root = lo + (hi - lo) * (level - vLo) / (vHi - vLo);
                        if (root >= lo && root <= hi && difference(root) == level)
                        {
                            cuts.Add(root);
                            continue;
                        }
                    }
                    var bracket = Bracket(lo, hi, x => AtOrPast(difference(x)) != atLeft);
                    var equalitySide = atLeft ? bracket.Lo : bracket.Hi;
                    var rounded = decimal.Round(equalitySide, 12);
                    cuts.Add(rounded >= lo && rounded <= hi && difference(rounded) == level ? rounded : equalitySide);
                }
            }
        }

        private static IReadOnlyList<ComparisonBreakEvenBand> CollectBands(SortedSet<decimal> cuts,
            Func<decimal, bool> recommended)
        {
            var bands = new List<ComparisonBreakEvenBand>();
            decimal? previous = null;
            foreach (var income in cuts)
            {
                if (previous is decimal from)
                {
                    var middle = (from + income) / 2;
                    if (middle > from && middle < income && recommended(middle))
                        Add(new(from, income, false, false));
                }
                if (recommended(income)) Add(new(income, income));
                previous = income;
            }
            return bands;

            void Add(ComparisonBreakEvenBand band)
            {
                if (bands.Count > 0 && bands[^1].ToIncome == band.FromIncome
                    && (bands[^1].ToInclusive || band.FromInclusive))
                    bands[^1] = bands[^1] with { ToIncome = band.ToIncome, ToInclusive = band.ToInclusive };
                else bands.Add(band);
            }
        }

        private static (ComparisonBreakEven Result, decimal[] ExtraPoints) FindBreakEven(SortedSet<decimal> knots,
            Func<decimal, decimal> difference, decimal zusCap)
        {
            var xs = knots.ToArray();
            var bands = new List<ComparisonBreakEvenBand>();
            var extra = new List<decimal>();
            var above = false;
            var below = false;

            for (int i = 0; i < xs.Length; i++)
            {
                var l = xs[i];
                var left = difference(l);
                var at = Sign(left);
                Observe(at);
                if (at == 0) Add(new(l, l));
                if (i == xs.Length - 1) break;

                var r = xs[i + 1];
                var right = difference(r);
                if (SegmentTurn(l, r, left, right, difference, zusCap) is decimal turn)
                {
                    var value = difference(turn);
                    Check(l, turn, left, value);
                    if (Sign(value) == 0) Add(new(turn, turn));
                    extra.Add(turn);
                    Check(turn, r, value, right);
                }
                else Check(l, r, left, right);

                void Check(decimal lo, decimal hi, decimal vLo, decimal vHi)
                {
                    int sLo = Sign(vLo), sHi = Sign(vHi);
                    Observe(sLo);
                    Observe(sHi);
                    if (sLo == 0 && sHi == 0)
                        Add(new(lo, hi));
                    if (sLo * sHi != -1) return;
                    var root = FirstAbove(lo, hi, x => sLo * difference(x) < 0);
                    Add(new(root, root));
                    extra.Add(root);
                }
            }

            var reason = bands.Count switch
            {
                0 when above => "IkzeAlwaysWins",
                0 => "IkeAlwaysWins",
                _ when !above && !below => "AlwaysTied",
                > 1 => "Multiple",
                _ when bands[0].FromIncome != bands[0].ToIncome => "TieRange",
                _ => "Unique"
            };
            return (new(reason == "Unique" ? decimal.Round(bands[0].FromIncome) : null, reason,
                bands.Select(b => b with { FromIncome = decimal.Round(b.FromIncome), ToIncome = decimal.Round(b.ToIncome) })
                    .ToArray()), extra.ToArray());

            static int Sign(decimal value) => Math.Abs(value) <= NetTolerance ? 0 : Math.Sign(value);
            void Observe(int sign)
            {
                above |= sign > 0;
                below |= sign < 0;
            }
            void Add(ComparisonBreakEvenBand band)
            {
                if (bands.Count > 0 && bands[^1].ToIncome == band.FromIncome)
                {
                    bands[^1] = bands[^1] with { ToIncome = band.ToIncome };
                }
                else bands.Add(band);
            }
        }

        // Between tax/refund knots the difference is affine, except for prorated young-relief ZUS.
        // Above the cap it can be a + b*x + d/x, with at most one turning point.
        private static decimal? SegmentTurn(decimal l, decimal r, decimal left, decimal right,
            Func<decimal, decimal> difference, decimal zusCap)
        {
            var mid = (l + r) / 2;
            if (l <= 0 || l < zusCap || r - l <= IncomeResolution || mid == l || mid == r) return null;
            var middle = difference(mid);
            // Secant slopes for a + b*x + d/x are b − d/(x1*x2).
            var s1 = (middle - left) / (mid - l);
            var s2 = (right - middle) / (r - mid);
            // Solve for (turn / r)^2 without constructing d, which can overflow
            // when two inverse-tax knots nearly coincide.
            var curvature = (s2 - s1) * (l / r);
            var d = curvature * (mid / r);
            var b = s2 * ((r - l) / r) + curvature;
            if (b == 0 || Math.Sign(d) != Math.Sign(b)) return null;
            var turn = (double)r * Math.Sqrt((double)d / (double)b);
            if (turn < (double)l || turn > (double)r) return null;
            var income = (decimal)turn;
            return income > l && income < r ? income : null;
        }
    }
}
