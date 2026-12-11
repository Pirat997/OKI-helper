using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Oki.Application.Quotes;

namespace Oki.Infrastructure.Quotes;

// Unofficial Yahoo search endpoint; only stocks and ETFs are returned. Currency is a guess from the exchange suffix
// (the real one is read from a live quote when the instrument is imported).
public class YahooSymbolSearch(HttpClient http, IMemoryCache cache, ILogger<YahooSymbolSearch> log) : ISymbolSearch
{
    private static readonly HashSet<string> UsExchanges = ["NMS", "NYQ", "NGM", "NCM", "ASE", "PCX", "BTS", "NYS", "NAS", "PNK"];

    public async Task<IReadOnlyList<SymbolMatch>> SearchAsync(string query, CancellationToken ct = default)
    {
        query = query.Trim();
        var key = $"ysearch:{query.ToLowerInvariant()}";
        if (cache.TryGetValue(key, out IReadOnlyList<SymbolMatch>? cached) && cached is not null) return cached;
        try
        {
            var url = $"https://query1.finance.yahoo.com/v1/finance/search?q={Uri.EscapeDataString(query)}&quotesCount=15&newsCount=0&listsCount=0";
            using var res = await http.GetAsync(url, ct);
            if (!res.IsSuccessStatusCode)
            {
                log.LogWarning("Symbol search for {Query} returned {Status}", query, (int)res.StatusCode);
                return [];
            }
            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var list = Parse(doc.RootElement);
            cache.Set(key, list, TimeSpan.FromMinutes(10));
            return list;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException)
        {
            log.LogWarning(e, "Symbol search failed for {Query}", query);
            return [];
        }
    }

    public static IReadOnlyList<SymbolMatch> Parse(JsonElement root)
    {
        var list = new List<SymbolMatch>();
        if (!root.TryGetProperty("quotes", out var quotes) || quotes.ValueKind != JsonValueKind.Array) return list;
        foreach (var q in quotes.EnumerateArray())
        {
            string? Str(string name) => q.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var provider = Str("symbol");
            var quoteType = Str("quoteType");
            if (provider is null || quoteType is not ("EQUITY" or "ETF")) continue;

            var dot = provider.LastIndexOf('.');
            var suffix = dot < 0 ? "" : provider[(dot + 1)..].ToUpperInvariant();
            var exchange = Str("exchange") ?? "";
            var market = suffix == "WA" ? "GPW" : suffix == "" && UsExchanges.Contains(exchange) ? "US" : "Other";
            var symbol = suffix == "WA" ? provider[..dot] : suffix is "DE" or "AS" or "PA" or "MI" or "SW" or "L" or "MC" ? provider[..dot] : provider;
            list.Add(new SymbolMatch(provider, symbol.ToUpperInvariant(), Str("longname") ?? Str("shortname") ?? provider,
                Str("exchDisp") ?? exchange, market, quoteType == "ETF" ? "ETF" : "Stock", CurrencyFor(suffix, market)));
        }
        return list;
    }

    private static string CurrencyFor(string suffix, string market) => suffix switch
    {
        "WA" => "PLN",
        "DE" or "AS" or "PA" or "MI" or "MC" or "F" => "EUR",
        "SW" => "CHF",
        "L" => "GBP",
        "" => market == "US" ? "USD" : "",
        _ => "",
    };
}
