using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Oki.Application.Quotes;

namespace Oki.Infrastructure.Quotes;

public class NbpFxProvider(HttpClient http, IMemoryCache cache, ILogger<NbpFxProvider> log) : IFxProvider
{
    // NBP publishes table A only on business days, so ask for a short window ending at `date` and use the latest table.
    public async Task<IReadOnlyList<FxQuote>> GetRatesAsync(DateOnly date, CancellationToken ct = default)
    {
        var key = $"fx:{date:yyyy-MM-dd}";
        if (cache.TryGetValue(key, out IReadOnlyList<FxQuote>? cached) && cached is not null) return cached;
        try
        {
            var url = $"https://api.nbp.pl/api/exchangerates/tables/A/{date.AddDays(-10):yyyy-MM-dd}/{date:yyyy-MM-dd}/?format=json";
            using var res = await http.GetAsync(url, ct);
            if (!res.IsSuccessStatusCode) return [];
            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var tables = doc.RootElement;
            if (tables.ValueKind != JsonValueKind.Array || tables.GetArrayLength() == 0) return [];

            var list = new List<FxQuote>();
            foreach (var row in tables[tables.GetArrayLength() - 1].GetProperty("rates").EnumerateArray())
            {
                var code = row.GetProperty("code").GetString()?.ToUpperInvariant();
                if (code is null || !row.TryGetProperty("mid", out var mid) || mid.ValueKind != JsonValueKind.Number) continue;
                list.Add(new FxQuote(code, mid.GetDecimal()));
            }
            list.Add(new FxQuote("PLN", 1m));
            cache.Set(key, (IReadOnlyList<FxQuote>)list, TimeSpan.FromMinutes(30));
            return list;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or TaskCanceledException)
        {
            log.LogWarning(e, "NBP FX fetch failed for {Date}", date);
            return [];
        }
    }
}
