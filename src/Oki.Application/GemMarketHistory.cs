using Oki.Application.Quotes;
using Oki.Domain;

namespace Oki.Application;

public class GemMarketHistory(IQuoteProvider quotes, IClock clock)
{
    public DateOnly LastCompletedMonth => MonthOf(clock.Today).AddMonths(-1);

    public async Task<Dictionary<DateOnly, decimal>[]> FetchAsync(IReadOnlyList<string> symbols, CancellationToken ct)
    {
        var end = LastCompletedMonth;
        var histories = await Task.WhenAll(symbols.Select(s => quotes.GetHistoryAsync(s, HistoryRanges.GemDaily, ct)));
        ct.ThrowIfCancellationRequested();
        return histories.Select(points => Monthly(points ?? [], end)).ToArray();
    }

    internal static Dictionary<DateOnly, decimal> Monthly(IEnumerable<PricePoint> points, DateOnly end) =>
        points.Where(p => p.Close > 0 && p.Date < end.AddMonths(1))
            .GroupBy(p => MonthOf(p.Date))
            .ToDictionary(g => g.Key, g => g.MaxBy(p => p.Date)!.Close);

    internal static List<GemMonthlyCloses> Align(Dictionary<DateOnly, decimal>[] histories, DateOnly? end = null)
    {
        var last = end ?? histories[0].Keys.Where(m => histories[1].ContainsKey(m) && histories[2].ContainsKey(m))
            .Select(m => (DateOnly?)m).Max();
        var result = new List<GemMonthlyCloses>();
        if (last is null) return result;
        for (var month = last.Value; histories[0].TryGetValue(month, out var us)
             && histories[1].TryGetValue(month, out var exUs) && histories[2].TryGetValue(month, out var bonds);
             month = month.AddMonths(-1))
        {
            result.Add(new(month, us, exUs, bonds));
            if (month == DateOnly.MinValue) break;
        }
        result.Reverse();
        return result;
    }

    private static DateOnly MonthOf(DateOnly date) => new(date.Year, date.Month, 1);
}
