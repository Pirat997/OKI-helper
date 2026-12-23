using System.Globalization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Oki.Application.Quotes;

namespace Oki.Infrastructure.Quotes;

// Fallback provider: Stooq daily CSV (Date,Open,High,Low,Close,Volume), end-of-day only.
public class StooqQuoteProvider(HttpClient http, IMemoryCache cache, ILogger<StooqQuoteProvider> log) : IQuoteProvider
{
    // Yahoo-style provider symbol -> (Stooq symbol, currency). Unknown exchanges are not guessed.
    internal static (string Symbol, string Currency)? Map(string providerSymbol)
    {
        var s = providerSymbol.ToLowerInvariant();
        var dot = s.LastIndexOf('.');
        if (dot < 0) return (s + ".us", "USD");
        return s[(dot + 1)..] switch
        {
            "wa" => (s[..dot] + ".pl", "PLN"),
            "de" => (s, "EUR"),
            "as" => (s[..dot] + ".nl", "EUR"),
            _ => null,
        };
    }

    private static decimal? ParseClose(string line, out DateOnly date)
    {
        date = default;
        var f = line.Split(',');
        if (f.Length < 5 || !DateOnly.TryParseExact(f[0].Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) return null;
        return decimal.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var close) ? close : null;
    }

    private async Task<List<(DateOnly Date, decimal Close)>?> DownloadAsync(string stooqSymbol, DateTime from, DateTime to, CancellationToken ct)
    {
        var url = $"https://stooq.com/q/d/l/?s={Uri.EscapeDataString(stooqSymbol)}&d1={from:yyyyMMdd}&d2={to:yyyyMMdd}&i=d";
        using var res = await http.GetAsync(url, ct);
        if (!res.IsSuccessStatusCode) return null;
        var rows = new List<(DateOnly, decimal)>();
        foreach (var line in (await res.Content.ReadAsStringAsync(ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1))
            if (ParseClose(line.Trim(), out var date) is { } close) rows.Add((date, close));
        return rows.Count > 0 ? rows : null;
    }

    public async Task<Quote?> GetQuoteAsync(string providerSymbol, CancellationToken ct = default)
    {
        if (Map(providerSymbol) is not var (symbol, currency)) return null;
        var key = $"stooq:q:{providerSymbol}";
        if (cache.TryGetValue(key, out Quote? cached)) return cached;
        try
        {
            var to = DateTime.UtcNow.Date;
            var rows = await DownloadAsync(symbol, to.AddDays(-10), to, ct);
            if (rows is null) return null;
            var last = rows[^1];
            var quote = new Quote(providerSymbol, providerSymbol, currency, last.Close, rows.Count > 1 ? rows[^2].Close : null,
                new DateTimeOffset(last.Date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
            cache.Set(key, quote, TimeSpan.FromMinutes(1));
            return quote;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException)
        {
            log.LogWarning(e, "Stooq quote fetch failed for {Symbol}", providerSymbol);
            return null;
        }
    }

    public async Task<IReadOnlyList<PricePoint>?> GetHistoryAsync(string providerSymbol, string range, CancellationToken ct = default)
    {
        if (!(HistoryRanges.IsValid(range) || range == HistoryRanges.GemDaily)
            || Map(providerSymbol) is not var (symbol, _)) return null;
        var key = $"stooq:h:{providerSymbol}:{range}";
        if (cache.TryGetValue(key, out IReadOnlyList<PricePoint>? cached) && cached is not null) return cached;
        var to = DateTime.UtcNow.Date;
        var from = range switch
        {
            "1m" => to.AddMonths(-1), "6m" => to.AddMonths(-6), "1y" => to.AddYears(-1),
            "5y" or HistoryRanges.GemDaily => to.AddYears(-5),
            _ => new DateTime(2000, 1, 1),
        };
        try
        {
            var rows = await DownloadAsync(symbol, from, to, ct);
            if (rows is null) return null;
            var points = rows.Select(r => new PricePoint(r.Date, Math.Round(r.Close, 4))).ToList();
            cache.Set(key, (IReadOnlyList<PricePoint>)points, TimeSpan.FromMinutes(10));
            return points;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException)
        {
            log.LogWarning(e, "Stooq history fetch failed for {Symbol}", providerSymbol);
            return null;
        }
    }
}
