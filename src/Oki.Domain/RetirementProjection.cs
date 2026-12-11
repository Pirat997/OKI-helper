namespace Oki.Domain;

public enum RetirementWrapper { IKE, IKZE, OKI }

public record ProjectionInput(int Year, int CurrentAge, int RetirementAge, decimal AnnualContribution,
    decimal ExpectedReturn, decimal Inflation, decimal ContributionGrowth, decimal AnnualGrossSalary,
    bool SelfEmployed = false, bool EarlyPension = false, int PriorContributionYears = 0,
    int? Seed = null, decimal Volatility = 0.15m, bool LinearTax = false);

/// <summary>Year labels the contribution year; Age is the age at the next anniversary.
/// Balance and RefundBalance are before exit taxes; Net includes both after liquidation.</summary>
public record ProjectionYear(int Year, int Age, decimal Contribution, decimal Refund, decimal Balance,
    decimal RefundBalance, decimal AssetTax, decimal BrokerageBalance, bool QualifiedExit,
    decimal Net, decimal BrokerageNet);

public record ProjectionBand(decimal P10, decimal P50, decimal P90);
public record ProjectionResult(IReadOnlyList<ProjectionYear> Years, decimal Net, decimal RealNet,
    decimal BrokerageNet, decimal FirstYearRefund, ProjectionBand? Band);

/// <summary>PLN, fractional rates, zero opening balances. The starting year's nominal limits, PIT scale
/// and salary are frozen. No fees, distributions, interim realization or annual tax rounding.
/// Prior years establish eligibility only (no inferred opening capital). Deposit on each opening
/// anniversary; liquidate on the closing anniversary before the next year's deposit.</summary>
/// <remarks>
/// RealNet is Net in opening-year PLN. Brokerage invests only the same accepted deposits; excess
/// planned savings are outside both scenarios. SelfEmployed selects the IKZE cap, not a PIT regime.
/// EarlyPension means pension rights have already been acquired. IKZE refunds buy into a separate
/// taxable account. Provisional OKI (2027 onward) charges an annual tax on post-growth assets above
/// OkiLimit, paid from assets; neither an annual deposit ceiling nor an additional exit tax.
/// A seed adds 1,000 common-return paths for the accounts within each scenario. Volatility is the
/// annual standard deviation before flooring losses at 100%; the floor can lift the sampled mean.
/// </remarks>
public static class RetirementProjection
{
    public const string Version = "retirement-projection-v1";
    private const int Paths = 1000;

    public static ProjectionResult Calculate(RetirementWrapper wrapper, ProjectionInput input, TaxYearConfig config)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(config);
        Validate(wrapper, input, config);
        try
        {
            var schedule = Schedule(wrapper, input, config);
            var years = new List<ProjectionYear>(schedule.Length);
            var net = Run(wrapper, input, config, schedule, years, null);
            var prices = 1m;
            foreach (var _ in schedule) prices *= 1 + input.Inflation;
            ProjectionBand? band = null;
            if (input.Seed is int seed)
            {
                if (input.Volatility == 0) band = new(net, net, net);
                else
                {
                    var random = new Random(seed);
                    var samples = new decimal[Paths];
                    for (int i = 0; i < Paths; i++)
                        samples[i] = Run(wrapper, input, config, schedule, null, random);
                    Array.Sort(samples);
                    // Nearest rank (one-based) of nominal after-tax terminal wealth.
                    band = new(samples[Paths / 10 - 1], samples[Paths / 2 - 1], samples[9 * Paths / 10 - 1]);
                }
            }
            return new(years.AsReadOnly(), net, net / prices, years[^1].BrokerageNet, years[0].Refund, band);
        }
        catch (ArithmeticException ex)
        {
            throw new ArgumentException("Projection exceeds decimal calculation range.", nameof(input), ex);
        }
    }

    private readonly record struct Payment(decimal Contribution, decimal Basis, decimal Refund, bool Qualified);

    private static Payment[] Schedule(RetirementWrapper wrapper, ProjectionInput p, TaxYearConfig c)
    {
        var payments = new Payment[p.RetirementAge - p.CurrentAge];
        var planned = p.AnnualContribution;
        var basis = 0m;
        var paidYears = p.PriorContributionYears;
        var cap = wrapper switch
        {
            RetirementWrapper.IKE => c.IkeLimit,
            RetirementWrapper.IKZE => p.SelfEmployed ? c.IkzeSelfEmployedLimit : c.IkzeLimit,
            _ => decimal.MaxValue // OKI's threshold is an asset exemption, not a deposit cap.
        };
        // IKE Act arts. 34 and 46; birth year inferred assuming anniversaries at the start of the year.
        int ikeYears = (p.Year - p.CurrentAge) switch { < 1946 => 3, < 1949 => 4, _ => 5 };
        for (int i = 0; i < payments.Length; i++)
        {
            int age = p.CurrentAge + i;
            var contribution = Math.Min(planned, cap);
            // For a minor, salary proxies eligible employment-contract earnings for the year.
            if (age < 18) contribution = Math.Min(contribution, p.AnnualGrossSalary);
            basis += contribution;
            if (contribution > 0) paidYears++;
            var refund = wrapper != RetirementWrapper.IKZE ? 0m : p.LinearTax
                ? c.PitLinearRate * contribution
                : Pit(p.AnnualGrossSalary, c) - Pit(p.AnnualGrossSalary - contribution, c);

            int cutoff = i + 1 - ikeYears;
            // Once the cutoff reaches the opening date all (unknown-sized) prior payments are old.
            // Until then their dates/amounts cannot establish the alternative majority test.
            decimal old = cutoff >= 0 ? payments[cutoff].Basis : 0;
            bool oldMajority = cutoff >= 0 && (old > basis - old
                || (p.PriorContributionYears > 0 && old == basis - old));
            bool qualified = wrapper switch
            {
                RetirementWrapper.IKE => age + 1 >= (p.EarlyPension ? 55 : 60)
                    && (paidYears >= ikeYears || oldMajority),
                RetirementWrapper.IKZE => age + 1 >= 65 && paidYears >= 5,
                _ => true // no age-conditioned exit tax in the provisional OKI model
            };
            payments[i] = new(contribution, basis, refund, qualified);
            if (i + 1 < payments.Length) planned *= 1 + p.ContributionGrowth;
        }
        return payments;
    }

    private static decimal Run(RetirementWrapper wrapper, ProjectionInput p, TaxYearConfig c, Payment[] payments,
        List<ProjectionYear>? rows, Random? random)
    {
        decimal balance = 0, sidecar = 0, refundBasis = 0, brokerage = 0, net = 0;
        for (int i = 0; i < payments.Length; i++)
        {
            var (contribution, basis, refund, qualified) = payments[i];
            var factor = 1 + p.ExpectedReturn;
            if (random != null)
            {
                // Independent normal simple returns (Box-Muller), floored at total loss.
                double z = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble()))
                    * Math.Cos(2 * Math.PI * random.NextDouble());
                factor = Math.Max(0, factor + p.Volatility * (decimal)z);
            }
            balance = (balance + contribution) * factor;
            brokerage = (brokerage + contribution) * factor;
            sidecar = sidecar * factor + refund; // Year-end refund first earns a return next year.
            refundBasis += refund;
            var assetTax = wrapper == RetirementWrapper.OKI ? c.OkiTaxRate * Math.Max(0, balance - c.OkiLimit) : 0;
            balance -= assetTax;
            if (rows == null && i != payments.Length - 1) continue;

            var exitTax = wrapper switch
            {
                RetirementWrapper.IKE when !qualified => GainsTax(balance, basis, c),
                RetirementWrapper.IKZE when qualified => balance * c.IkzeExitRate,
                // Linear taxpayers: the withdrawal is taxed on the scale on its own, outside business income.
                RetirementWrapper.IKZE when p.LinearTax => Pit(balance, c),
                // Exit at next anniversary: same gross salary, no further IKZE deduction that year.
                RetirementWrapper.IKZE => Pit(p.AnnualGrossSalary + balance, c) - Pit(p.AnnualGrossSalary, c),
                _ => 0
            };
            net = balance - exitTax + sidecar - GainsTax(sidecar, refundBasis, c);
            rows?.Add(new(p.Year + i, p.CurrentAge + i + 1, contribution, refund, balance, sidecar,
                assetTax, brokerage, qualified, net, brokerage - GainsTax(brokerage, basis, c)));
        }
        return net;
    }

    private static decimal GainsTax(decimal value, decimal basis, TaxYearConfig c) =>
        Math.Max(0, value - basis) * c.BelkaRate;

    // Gross salary proxies scale-taxable income before deduction; ignores ZUS, other reliefs and filing status.
    private static decimal Pit(decimal income, TaxYearConfig c) =>
        Math.Max(0, Math.Min(income, c.PitThreshold) - c.PitAllowance) * c.PitLowerRate
        + Math.Max(0, income - c.PitThreshold) * c.PitUpperRate;

    private static void Validate(RetirementWrapper wrapper, ProjectionInput p, TaxYearConfig c)
    {
        if (!Enum.IsDefined(wrapper)) throw new ArgumentException("Unknown retirement wrapper.", nameof(wrapper));
        int minAge = wrapper == RetirementWrapper.OKI ? 18 : 16;
        int launchYear = wrapper switch { RetirementWrapper.IKE => 2004, RetirementWrapper.IKZE => 2012, _ => 2027 };
        if (p.CurrentAge < minAge || p.RetirementAge is < 1 or > 120 || p.CurrentAge >= p.RetirementAge)
            throw new ArgumentException($"Entry age must be at least {minAge}; exit must be later and at most 120.");
        if (p.Year < launchYear || p.Year > 9999 - (p.RetirementAge - p.CurrentAge) || p.Year != c.Year)
            throw new ArgumentException("Invalid projection year, unavailable wrapper, or mismatched tax year.");
        if (p.AnnualContribution < 0 || p.AnnualGrossSalary < 0 || p.PriorContributionYears < 0
            || p.PriorContributionYears > Math.Min(p.CurrentAge - minAge, p.Year - launchYear))
            throw new ArgumentException("Negative amount or impossible prior contribution history.");
        if (p.ExpectedReturn is < -1 or > 1 || p.Inflation is <= -1 or > 1
            || p.ContributionGrowth is < -1 or > 1 || p.Volatility is < 0 or > 1)
            throw new ArgumentException("Rates must be fractions between -1 and 1; inflation > -1 and volatility >= 0.");
        static bool InvalidRate(decimal rate) => rate is < 0 or > 1;
        if (c.IkeLimit < 0 || c.IkzeLimit < 0 || c.IkzeSelfEmployedLimit < 0 || c.OkiLimit < 0
            || c.PitAllowance < 0 || c.PitThreshold < c.PitAllowance || c.PitUpperRate < c.PitLowerRate
            || InvalidRate(c.PitLowerRate) || InvalidRate(c.PitUpperRate) || InvalidRate(c.BelkaRate)
            || InvalidRate(c.IkzeExitRate) || InvalidRate(c.OkiTaxRate) || InvalidRate(c.PitLinearRate))
            throw new ArgumentException("Invalid tax limits, PIT brackets or fractional tax rates.", nameof(c));
    }
}
