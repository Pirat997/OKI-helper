using System.Net;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Oki.Infrastructure.Quotes;

namespace Oki.Api.Tests;

public class ProviderTests
{
    private class StubHandler(string body, Action<Uri>? onRequest = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            onRequest?.Invoke(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    [Fact]
    public async Task Stooq_maps_warsaw_symbols_and_uses_last_two_closes()
    {
        Uri? seen = null;
        var csv = "Date,Open,High,Low,Close,Volume\n2026-01-05,1,1,1,50,1\n2026-01-06,1,1,1,55,1\n";
        var provider = new StooqQuoteProvider(new HttpClient(new StubHandler(csv, u => seen = u)), new MemoryCache(new MemoryCacheOptions()), NullLogger<StooqQuoteProvider>.Instance);

        var quote = await provider.GetQuoteAsync("PKN.WA");

        Assert.NotNull(quote);
        Assert.Contains("s=pkn.pl", seen!.Query);
        Assert.Equal("PLN", quote!.Currency);
        Assert.Equal(55m, quote.Price);
        Assert.Equal(50m, quote.PreviousClose);
    }

    [Fact]
    public async Task Stooq_does_not_guess_unknown_exchanges()
    {
        var provider = new StooqQuoteProvider(new HttpClient(new StubHandler("")), new MemoryCache(new MemoryCacheOptions()), NullLogger<StooqQuoteProvider>.Instance);
        Assert.Null(await provider.GetQuoteAsync("ABC.XYZ"));
    }

    [Fact]
    public async Task Nbp_uses_the_latest_table_in_the_window()
    {
        var json = """
            [{"table":"A","effectiveDate":"2026-01-08","rates":[{"code":"USD","mid":3.9}]},
             {"table":"A","effectiveDate":"2026-01-09","rates":[{"code":"USD","mid":4.0},{"code":"EUR","mid":4.3}]}]
            """;
        var provider = new NbpFxProvider(new HttpClient(new StubHandler(json)), new MemoryCache(new MemoryCacheOptions()), NullLogger<NbpFxProvider>.Instance);

        var rates = await provider.GetRatesAsync(new DateOnly(2026, 1, 11)); // a Sunday

        Assert.Equal(4.0m, rates.Single(r => r.Currency == "USD").Mid);
        Assert.Contains(rates, r => r.Currency == "EUR");
    }
}
