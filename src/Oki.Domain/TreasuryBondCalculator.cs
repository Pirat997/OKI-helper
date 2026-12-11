namespace Oki.Domain;

public sealed record BondTerms(TreasuryBondSeries Series, DateOnly PurchaseDate, int Quantity,
    decimal FirstRatePercent, decimal MarginPercent, decimal IndexRatePercent, decimal FeePerBond);

public sealed record BondPayment(DateOnly Date, string Kind, decimal Amount);

public sealed record BondValuation(DateOnly AsOf, DateOnly MaturityDate, decimal Principal,
    decimal CurrentValue, decimal PaidCoupons, decimal EarlyRedemptionValue, IReadOnlyList<BondPayment> Calendar);

public static class TreasuryBondCalculator
{
    private const decimal FaceValue = 100m;

    public static Dictionary<string, string[]> Validate(BondTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        Dictionary<string, string[]> errors = new();
        if (!Enum.IsDefined(terms.Series))
            errors[nameof(terms.Series)] = ["Unknown treasury bond series."];
        if (terms.PurchaseDate.Year is < 1900 or > 9989)
            errors[nameof(terms.PurchaseDate)] = ["Purchase year must be between 1900 and 9989."];
        if (terms.Quantity is < 1 or > 1_000_000)
            errors[nameof(terms.Quantity)] = ["Quantity must be between 1 and 1,000,000."];
        if (terms.FirstRatePercent is < 0 or > 100)
            errors[nameof(terms.FirstRatePercent)] = ["First rate must be between 0 and 100 percent."];
        if (terms.MarginPercent is < 0 or > 100)
            errors[nameof(terms.MarginPercent)] = ["Margin must be between 0 and 100 percent."];
        if (terms.IndexRatePercent is < -100 or > 100)
            errors[nameof(terms.IndexRatePercent)] = ["Index rate must be between -100 and 100 percent."];
        if (terms.FeePerBond is < 0 or > FaceValue)
            errors[nameof(terms.FeePerBond)] = ["Fee must be between 0 and 100 PLN per bond."];
        return errors;
    }

    /// <summary>
    /// Gross PLN estimate: annual and monthly periods earn the annual rate or 1/12 of it,
    /// prorated by actual elapsed days / days in that period. OTS instead uses actual/365.
    /// Periods are anchored to purchase, without business-day shifts. Interest is rounded to
    /// grosze per bond before payout or capitalization. Reset rates use the supplied constant index.
    /// </summary>
    public static BondValuation Calculate(BondTerms terms, DateOnly asOf)
    {
        var errors = Validate(terms);
        if (errors.Count != 0)
            throw new ArgumentException(string.Join(" ", errors.Values.SelectMany(e => e)), nameof(terms));

        var (periods, monthsPerPeriod) = terms.Series switch
        {
            TreasuryBondSeries.EDO => (10, 12),
            TreasuryBondSeries.COI => (4, 12),
            TreasuryBondSeries.ROR => (12, 1),
            TreasuryBondSeries.DOR => (24, 1),
            TreasuryBondSeries.TOS => (3, 12),
            TreasuryBondSeries.OTS => (1, 3),
            _ => throw new ArgumentOutOfRangeException(nameof(terms))
        };
        var start = terms.PurchaseDate;
        var maturity = start.AddMonths(periods * monthsPerPeriod);
        var distributes = terms.Series is TreasuryBondSeries.COI or TreasuryBondSeries.ROR or TreasuryBondSeries.DOR;
        List<BondPayment> calendar = [];
        decimal balance = FaceValue, current = 0, paid = 0;
        for (int period = 1; period <= periods; period++)
        {
            var end = terms.PurchaseDate.AddMonths(period * monthsPerPeriod);
            var days = end.DayNumber - start.DayNumber;
            var rate = period == 1 ? terms.FirstRatePercent : terms.Series switch
            {
                TreasuryBondSeries.EDO or TreasuryBondSeries.COI => Math.Max(0, terms.IndexRatePercent) + terms.MarginPercent,
                TreasuryBondSeries.ROR or TreasuryBondSeries.DOR => Math.Max(0, terms.IndexRatePercent + terms.MarginPercent),
                _ => terms.FirstRatePercent
            };
            decimal annualInterest = balance * rate / 100m;
            int divisor = terms.Series == TreasuryBondSeries.OTS ? 365 : days * (12 / monthsPerPeriod);
            decimal Interest(int elapsed) => Money(annualInterest * elapsed / divisor);
            var interest = Interest(days);
            if (asOf >= start && asOf < end)
                current = balance + Interest(asOf.DayNumber - start.DayNumber);

            if (end == maturity)
            {
                var proceeds = balance + interest;
                calendar.Add(new(end, "Maturity", proceeds * terms.Quantity));
                if (asOf >= maturity) current = proceeds;
            }
            else if (distributes)
            {
                calendar.Add(new(end, "Coupon", interest * terms.Quantity));
                if (asOf >= end) paid += interest;
            }
            else
                balance += interest;
            start = end;
        }

        // Model the fee as a deduction from undistributed interest only; OTS forfeits it all.
        decimal redemption = asOf < terms.PurchaseDate ? 0 : asOf >= maturity ? current :
            terms.Series == TreasuryBondSeries.OTS ? FaceValue : Math.Max(FaceValue, Money(current - terms.FeePerBond));
        return new(asOf, maturity, asOf < terms.PurchaseDate ? 0 : FaceValue * terms.Quantity,
            current * terms.Quantity, paid * terms.Quantity, redemption * terms.Quantity, calendar.AsReadOnly());
    }

    private static decimal Money(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
}
