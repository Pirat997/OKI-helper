namespace Oki.Domain.Portfolio;

public record CashFlow(DateOnly Date, decimal Amount);

// Money-weighted annualized return (XIRR) via Newton-Raphson with a bisection fallback.
// Needs at least one negative and one positive cash flow; otherwise no rate solves the equation.
public static class XirrCalculator
{
    public static double? Calculate(IReadOnlyList<CashFlow> flows)
    {
        if (flows.Count < 2) return null;
        var ordered = flows.OrderBy(f => f.Date).ToList();
        var t0 = ordered[0].Date;
        if (!ordered.Any(f => f.Amount > 0) || !ordered.Any(f => f.Amount < 0)) return null;

        double Npv(double rate)
        {
            double sum = 0;
            foreach (var f in ordered)
            {
                var years = (f.Date.ToDateTime(TimeOnly.MinValue) - t0.ToDateTime(TimeOnly.MinValue)).TotalDays / 365.0;
                sum += (double)f.Amount / Math.Pow(1 + rate, years);
            }
            return sum;
        }

        double NpvDerivative(double rate)
        {
            double sum = 0;
            foreach (var f in ordered)
            {
                var years = (f.Date.ToDateTime(TimeOnly.MinValue) - t0.ToDateTime(TimeOnly.MinValue)).TotalDays / 365.0;
                if (years == 0) continue;
                sum += (double)f.Amount * -years / Math.Pow(1 + rate, years + 1);
            }
            return sum;
        }

        var rate = 0.1;
        for (var i = 0; i < 100; i++)
        {
            var value = Npv(rate);
            var deriv = NpvDerivative(rate);
            if (Math.Abs(deriv) < 1e-10) break;
            var next = rate - value / deriv;
            if (double.IsNaN(next) || double.IsInfinity(next) || next <= -0.999999) break;
            if (Math.Abs(next - rate) < 1e-7) return next;
            rate = next;
        }

        // Fallback: bisection over a wide, sane range.
        double lo = -0.9999, hi = 10;
        var nLo = Npv(lo);
        var nHi = Npv(hi);
        if (double.IsNaN(nLo) || double.IsNaN(nHi) || nLo * nHi > 0) return double.IsNaN(rate) ? null : rate;
        for (var i = 0; i < 200; i++)
        {
            var mid = (lo + hi) / 2;
            var nMid = Npv(mid);
            if (Math.Abs(nMid) < 1e-6) return mid;
            if (nLo * nMid < 0) { hi = mid; nHi = nMid; } else { lo = mid; nLo = nMid; }
        }
        return (lo + hi) / 2;
    }
}
