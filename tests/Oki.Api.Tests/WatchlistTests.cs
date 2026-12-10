using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Oki.Infrastructure.Quotes;

namespace Oki.Api.Tests;

public class WatchlistTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private static object VwceHit => new { providerSymbol = "VWCE.DE", symbol = "VWCE", name = "Vanguard FTSE All-World UCITS", market = "Other", type = "ETF", currency = "EUR", watch = true };

    [Fact]
    public async Task Search_merges_catalog_and_external_results_without_duplicates()
    {
        var u = await f.LoginAsync("wl-search@test.pl");
        var external = await u.GetFromJsonAsync<JsonElement>("/api/instruments/search?q=zzz");
        Assert.Equal(1, external.GetArrayLength());
        Assert.Equal(JsonValueKind.Null, external[0].GetProperty("instrumentId").ValueKind);

        Assert.Equal(HttpStatusCode.OK, (await u.PostAsJsonAsync("/api/instruments/import", new { providerSymbol = "ZZZ.DE", symbol = "ZZZ", name = "Zzz Fund", market = "Other", type = "ETF", currency = "EUR", watch = true })).StatusCode);

        var after = await u.GetFromJsonAsync<JsonElement>("/api/instruments/search?q=zzz");
        Assert.Equal(1, after.GetArrayLength());
        Assert.True(after[0].GetProperty("inWatchlist").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, after[0].GetProperty("instrumentId").ValueKind);
    }

    [Fact]
    public async Task Import_is_idempotent_and_watchlists_are_per_user()
    {
        var u1 = await f.LoginAsync("wl-1@test.pl");
        var u2 = await f.LoginAsync("wl-2@test.pl");
        var first = await (await u1.PostAsJsonAsync("/api/instruments/import", VwceHit)).Content.ReadFromJsonAsync<JsonElement>();
        var second = await (await u2.PostAsJsonAsync("/api/instruments/import", new { providerSymbol = "VWCE.DE", symbol = "VWCE", name = "x", market = "Other", type = "ETF", watch = false })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(first.GetProperty("id").GetInt32(), second.GetProperty("id").GetInt32());
        Assert.Equal("VWCE.DE", first.GetProperty("providerSymbol").GetString());

        var list1 = await u1.GetFromJsonAsync<JsonElement>("/api/watchlist");
        Assert.Equal(1, list1.GetArrayLength());
        Assert.Equal(110m, list1[0].GetProperty("price").GetDecimal());
        Assert.Equal(0, (await u2.GetFromJsonAsync<JsonElement>("/api/watchlist")).GetArrayLength());

        var id = first.GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.NoContent, (await u2.PostAsync($"/api/watchlist/{id}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await u2.DeleteAsync($"/api/watchlist/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await u2.DeleteAsync($"/api/watchlist/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await u2.PostAsync("/api/watchlist/99999", null)).StatusCode);
        Assert.Equal(1, (await u1.GetFromJsonAsync<JsonElement>("/api/watchlist")).GetArrayLength());
    }

    [Fact]
    public async Task Search_requires_auth()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.CreateClient().GetAsync("/api/instruments/search?q=a")).StatusCode);
    }

    [Fact]
    public void Yahoo_search_parser_keeps_stocks_and_etfs_and_maps_markets()
    {
        using var doc = JsonDocument.Parse("""
            {"quotes":[
              {"symbol":"PKN.WA","quoteType":"EQUITY","exchange":"WSE","exchDisp":"Warsaw","shortname":"ORLEN"},
              {"symbol":"AAPL","quoteType":"EQUITY","exchange":"NMS","exchDisp":"NASDAQ","longname":"Apple Inc."},
              {"symbol":"VWCE.DE","quoteType":"ETF","exchange":"GER","exchDisp":"XETRA","shortname":"Vanguard"},
              {"symbol":"BTC-USD","quoteType":"CRYPTOCURRENCY","exchange":"CCC"}]}
            """);
        var hits = YahooSymbolSearch.Parse(doc.RootElement);
        Assert.Equal(3, hits.Count);
        Assert.Equal(("GPW", "PKN", "PLN"), (hits[0].Market, hits[0].Symbol, hits[0].Currency));
        Assert.Equal(("US", "USD"), (hits[1].Market, hits[1].Currency));
        Assert.Equal(("Other", "ETF", "EUR"), (hits[2].Market, hits[2].Type, hits[2].Currency));
    }
}
