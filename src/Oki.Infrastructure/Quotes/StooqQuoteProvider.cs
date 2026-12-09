using System.Globalization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Oki.Application.Quotes;

namespace Oki.Infrastructure.Quotes;

public class StooqQuoteProvider(HttpClient http, IMemoryCache cache, ILogger<StooqQuoteProvider> log) : IQuoteProvider
{
    private static string StooqSymbol(string providerSymbol)
    {
        if (providerSymbol.EndsWith(".WA", StringComparison.OrdinalIgnoreCase)) return providerSymbol[..^3].ToLowerInvariant() + ".pl";
        if (providerSymbol.EndsWith(".DE", StringComparison.OrdinalIgnoreCase) || providerSymbol.EndsWith(".AS", StringComparison.OrdinalIgnoreCase))
            return providerSymbol[..providerSymbol.LastIndexOf('.')].ToLowerInvariant();
        return providerSymbol.Contains('.') ? providerSymbol.ToLowerInvariant() : providerSymbol.ToLowerInvariant() + ".us";
    }

    public async Task<Quote?> GetQuoteAsync(string providerSymbol, CancellationToken ct = default)
    {
        var key = $"stooq:q:{providerSymbol}";
        if (cache.TryGetValue(key, out Quote? cached)) return cached;
        try
        {
            var symbol = StooqSymbol(providerSymbol);
            using var res = await http.GetAsync($"https://stooq.com/q/d/l/?s={Uri.EscapeDataString(symbol)}&i=d", ct);
            if (!res.IsSuccessStatusCode) return null;
            var lines = (await res.Content.ReadAsStringAsync(ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2) return null;
            var fields = lines[^1].Split(',');
            if (fields.Length < 5 || !decimal.TryParse(fields[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var close))
                return null;
            var quote = new Quote(providerSymbol, providerSymbol, providerSymbol.EndsWith(".WA") ? "PLN" : "USD", close, null, null);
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
        var key = $"stooq:h:{providerSymbol}:{range}";
        if (cache.TryGetValue(key, out IReadOnlyList<PricePoint>? cached)) return cached;
        var to = DateTime.UtcNow.Date;
        var from = range switch
        {
            "1m" => to.AddMonths(-1), "6m" => to.AddMonths(-6), "1y" => to.AddYears(-1),
            "5y" => to.AddYears(-5), _ => new DateTime(2000, 1, 1)
        };
        try
        {
            var symbol = StooqSymbol(providerSymbol);
            var url = $"https://stooq.com/q/d/l/?s={Uri.EscapeDataString(symbol)}&d1={from:yyyyMMdd}&d2={to:yyyyMMdd}&i=d";
            using var res = await http.GetAsync(url, ct);
            if (!res.IsSuccessStatusCode) return null;
            var lines = (await res.Content.ReadAsStringAsync(ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var points = new List<PricePoint>();
            for (var i = 1; i < lines.Length; i++)
            {
                var fields = lines[i].Split(',');
                if (fields.Length < 5 || !DateOnly.TryParseExact(fields[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
                if (decimal.TryParse(fields[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var close))
                    points.Add(new PricePoint(date, Math.Round(close, 4)));
            }
            if (points.Count == 0) return null;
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
