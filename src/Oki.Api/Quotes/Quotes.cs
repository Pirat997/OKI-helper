using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace Oki.Api.Quotes;

public record Quote(string Symbol, string Name, string Currency, decimal Price, decimal? PreviousClose, DateTimeOffset? Time)
{
    public decimal? Change => PreviousClose is > 0 ? Price - PreviousClose : null;
    public decimal? ChangePercent => PreviousClose is > 0 ? (Price - PreviousClose) / PreviousClose * 100 : null;
}

public record PricePoint(DateOnly Date, decimal Close);

public interface IQuoteProvider
{
    Task<Quote?> GetQuoteAsync(string providerSymbol, CancellationToken ct = default);
    Task<IReadOnlyList<PricePoint>?> GetHistoryAsync(string providerSymbol, string range, CancellationToken ct = default);
}

// Unofficial, delayed data; kept behind IQuoteProvider so it can be swapped.
public class YahooQuoteProvider(HttpClient http, IMemoryCache cache, ILogger<YahooQuoteProvider> log) : IQuoteProvider
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(1);

    public async Task<Quote?> GetQuoteAsync(string providerSymbol, CancellationToken ct = default)
    {
        if (cache.TryGetValue(providerSymbol, out Quote? cached)) return cached;
        try
        {
            var url = $"https://query1.finance.yahoo.com/v8/finance/chart/{Uri.EscapeDataString(providerSymbol)}?interval=1d&range=5d";
            using var res = await http.GetAsync(url, ct);
            if (!res.IsSuccessStatusCode) return null;
            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var meta = doc.RootElement.GetProperty("chart").GetProperty("result")[0].GetProperty("meta");
            var quote = new Quote(
                providerSymbol,
                meta.TryGetProperty("longName", out var n) ? n.GetString() ?? providerSymbol : providerSymbol,
                meta.GetProperty("currency").GetString() ?? "",
                meta.GetProperty("regularMarketPrice").GetDecimal(),
                meta.TryGetProperty("chartPreviousClose", out var p) ? p.GetDecimal() : null,
                meta.TryGetProperty("regularMarketTime", out var t) ? DateTimeOffset.FromUnixTimeSeconds(t.GetInt64()) : null);
            cache.Set(providerSymbol, quote, Ttl);
            return quote;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or TaskCanceledException)
        {
            log.LogWarning(e, "Quote fetch failed for {Symbol}", providerSymbol);
            return null;
        }
    }

    private static readonly Dictionary<string, (string Range, string Interval)> Ranges = new()
    {
        ["1m"] = ("1mo", "1d"), ["6m"] = ("6mo", "1d"), ["1y"] = ("1y", "1d"),
        ["5y"] = ("5y", "1wk"), ["max"] = ("max", "1mo"),
    };

    public static bool IsValidRange(string range) => Ranges.ContainsKey(range);

    public async Task<IReadOnlyList<PricePoint>?> GetHistoryAsync(string providerSymbol, string range, CancellationToken ct = default)
    {
        if (!Ranges.TryGetValue(range, out var r)) return null;
        var key = $"hist:{providerSymbol}:{range}";
        if (cache.TryGetValue(key, out IReadOnlyList<PricePoint>? cached)) return cached;
        try
        {
            var url = $"https://query1.finance.yahoo.com/v8/finance/chart/{Uri.EscapeDataString(providerSymbol)}?interval={r.Interval}&range={r.Range}";
            using var res = await http.GetAsync(url, ct);
            if (!res.IsSuccessStatusCode) return null;
            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var result = doc.RootElement.GetProperty("chart").GetProperty("result")[0];
            var times = result.GetProperty("timestamp");
            var closes = result.GetProperty("indicators").GetProperty("quote")[0].GetProperty("close");
            var points = new List<PricePoint>();
            for (var i = 0; i < times.GetArrayLength(); i++)
            {
                if (closes[i].ValueKind != JsonValueKind.Number) continue;
                var date = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(times[i].GetInt64()).UtcDateTime);
                points.Add(new PricePoint(date, Math.Round(closes[i].GetDecimal(), 4)));
            }
            cache.Set(key, (IReadOnlyList<PricePoint>)points, TimeSpan.FromMinutes(10));
            return points;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or TaskCanceledException)
        {
            log.LogWarning(e, "History fetch failed for {Symbol}", providerSymbol);
            return null;
        }
    }
}

