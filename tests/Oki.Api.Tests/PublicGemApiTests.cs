using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Oki.Application;
using Oki.Application.Quotes;
using Oki.Domain;
using Oki.Infrastructure.Persistence;

namespace Oki.Api.Tests;

public class PublicGemApiTests : IDisposable
{
    private const string Api = "/api/public/gem";
    private const string Us = "US-ETF";
    private const string ExUs = "EXUS.DE";
    private const string Bonds = "BOND.L";
    private static readonly DateOnly FirstMonth = new(2024, 1, 1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    private readonly GemFactory _factory = new();
    private static readonly object DefaultConfig = new
    {
        equityUsSymbol = Us,
        equityExUsSymbol = ExUs,
        bondsSymbol = Bonds
    };

    private record SignalResponse(GemSignalDto CurrentSignal, GemSignalDto[] History);

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Anonymous_instrument_search_returns_existing_search_dto()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync($"{Api}/instruments?q=zzz");
        var matches = await ReadOk<SearchResultDto[]>(response);
        Assert.Equal(new SearchResultDto(null, "ZZZ", "Zzz Fund", "Other", "ETF", "EUR", "ZZZ.DE", "XETRA", false),
            Assert.Single(matches));
    }

    [Fact]
    public async Task Anonymous_signal_defaults_to_twelve_months_and_uses_only_completed_months()
    {
        using var client = _factory.CreateClient();
        using var response = await client.PostAsJsonAsync($"{Api}/signal", DefaultConfig);
        var result = await ReadOk<SignalResponse>(response);

        Assert.Equal(Enumerable.Range(0, 6).Select(i => new DateOnly(2025, 2, 1).AddMonths(i).AddDays(-1)),
            result.History.Select(s => s.Date));
        Assert.Equal(result.History[^1], result.CurrentSignal);
        var signal = result.CurrentSignal;
        Assert.Equal(GemAsset.EquityExUs, signal.Signal);
        Assert.Equal(120m / 150m, signal.EquityUsReturn);
        Assert.Equal(220m / 110m, signal.EquityExUsReturn);
        Assert.Equal(12m / 105m, signal.BondsReturn);
        Assert.False(string.IsNullOrWhiteSpace(signal.EngineVersion));
        AssertDailyFetches();
    }

    [Fact]
    public async Task Signal_honors_explicit_lookback_and_skip()
    {
        using var client = _factory.CreateClient();
        using var response = await client.PostAsJsonAsync($"{Api}/signal", new
        {
            equityUsSymbol = " us-etf ", equityExUsSymbol = ExUs, bondsSymbol = Bonds,
            lookbackMonths = 1, skipMostRecentMonth = true
        });
        var result = await ReadOk<SignalResponse>(response);

        Assert.Equal(new DateOnly(2024, 3, 31), result.History[0].Date);
        Assert.Equal(new DateOnly(2025, 6, 30), result.CurrentSignal.Date);
        // June's signal uses the April-to-May return, not May-to-June.
        Assert.Equal(170m / 130m, result.CurrentSignal.EquityExUsReturn);
        AssertDailyFetches();
    }

    [Fact]
    public async Task Anonymous_backtest_uses_warmup_without_counting_it_and_charges_cost_on_switch()
    {
        using var client = _factory.CreateClient();
        using var response = await client.PostAsJsonAsync($"{Api}/backtest", new
        {
            equityUsSymbol = Us, equityExUsSymbol = ExUs, bondsSymbol = Bonds,
            lookbackMonths = 12, skipMostRecentMonth = false, months = 2, costBps = 100
        });
        var result = await ReadOk<GemBacktestResult>(response);

        Assert.Collection(result.Curve,
            may =>
            {
                Assert.Equal(new DateOnly(2025, 5, 1), may.Date);
                // April still favors US; May's ex-US spike cannot affect May's holding.
                Assert.Equal(GemAsset.EquityUs, may.Holding);
                Assert.Equal(104m, may.StrategyValue);
            },
            june =>
            {
                Assert.Equal(new DateOnly(2025, 6, 1), june.Date);
                Assert.Equal(GemAsset.EquityExUs, june.Holding);
                Assert.Equal(113.256m, june.StrategyValue); // 104 * 1.10 * 0.99
            });
        Assert.Equal(13.256m, result.Strategy.TotalReturnPercent);
        AssertDailyFetches();
    }

    [Theory]
    [InlineData(false, 2, 5)]
    [InlineData(true, 3, 4)]
    public async Task Backtest_without_month_limit_starts_after_warmup(bool skip, int firstMonth, int periods)
    {
        using var client = _factory.CreateClient();
        using var response = await client.PostAsJsonAsync($"{Api}/backtest", new
        {
            equityUsSymbol = Us, equityExUsSymbol = ExUs, bondsSymbol = Bonds, skipMostRecentMonth = skip
        });
        var result = await ReadOk<GemBacktestResult>(response);

        Assert.Equal(Enumerable.Range(0, periods).Select(i => new DateOnly(2025, firstMonth, 1).AddMonths(i)),
            result.Curve.Select(p => p.Date));
    }

    [Theory]
    [InlineData("signal", """{"equityUsSymbol":"not/a/ticker","equityExUsSymbol":"EXUS.DE","bondsSymbol":"BOND.L"}""", "equityUsSymbol")]
    [InlineData("signal", """{"equityUsSymbol":"US-ETF","equityExUsSymbol":"EXUS.DE"}""", "bondsSymbol")]
    [InlineData("signal", """{"equityUsSymbol":"US-ETF","equityExUsSymbol":"EXUS.DE","bondsSymbol":" us-etf "}""", "instruments")]
    [InlineData("signal", """{"equityUsSymbol":"US-ETF","equityExUsSymbol":"EXUS.DE","bondsSymbol":"BOND.L","lookbackMonths":0}""", "lookbackMonths")]
    [InlineData("backtest", """{"equityUsSymbol":"US-ETF","equityExUsSymbol":"EXUS.DE","bondsSymbol":"BOND.L","months":0}""", "months")]
    [InlineData("backtest", """{"equityUsSymbol":"US-ETF","equityExUsSymbol":"EXUS.DE","bondsSymbol":"BOND.L","costBps":-1}""", "costBps")]
    public async Task Invalid_input_is_rejected_before_fetching_quotes(string route, string body, string field)
    {
        using var client = _factory.CreateClient();
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync($"{Api}/{route}", content);

        Assert.NotEmpty(await ReadErrors(response, field));
        Assert.Empty(_factory.Quotes.HistoryCalls);
    }

    [Theory]
    [InlineData("signal", false)]
    [InlineData("signal", true)]
    [InlineData("backtest", false)]
    [InlineData("backtest", true)]
    public async Task Missing_or_gapped_history_is_rejected_and_names_the_ticker(string route, bool missing)
    {
        _factory.Quotes.MissingBonds = missing;
        _factory.Quotes.BondGap = missing ? null : new DateOnly(2025, 1, 1);
        using var client = _factory.CreateClient();
        using var response = await client.PostAsJsonAsync($"{Api}/{route}", DefaultConfig);

        var messages = await ReadErrors(response, "history");
        Assert.Contains(messages, message => message.Contains(Bonds, StringComparison.Ordinal));
        AssertDailyFetches();
    }

    [Fact]
    public async Task Successful_public_requests_do_not_write_to_the_database()
    {
        using var client = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.OpenConnectionAsync();
        using var version = db.Database.GetDbConnection().CreateCommand();
        // SQLite reports commits by other connections relative to this open connection.
        version.CommandText = "PRAGMA data_version;";
        var before = Assert.IsType<long>(await version.ExecuteScalarAsync());

        using var search = await client.GetAsync($"{Api}/instruments?q=");
        using var signal = await client.PostAsJsonAsync($"{Api}/signal", DefaultConfig);
        using var backtest = await client.PostAsJsonAsync($"{Api}/backtest", DefaultConfig);
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        Assert.Equal(HttpStatusCode.OK, signal.StatusCode);
        Assert.Equal(HttpStatusCode.OK, backtest.StatusCode);
        Assert.Equal(before, Assert.IsType<long>(await version.ExecuteScalarAsync()));
    }

    private void AssertDailyFetches() =>
        Assert.Equal(new[] { (Bonds, "gem-daily"), (ExUs, "gem-daily"), (Us, "gem-daily") },
            _factory.Quotes.HistoryCalls.OrderBy(c => c.Symbol, StringComparer.Ordinal));

    private static async Task<T> ReadOk<T>(HttpResponseMessage response) where T : class
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Assert.IsType<T>(await response.Content.ReadFromJsonAsync<T>(Json));
    }

    private static async Task<string[]> ReadErrors(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        return Assert.Contains(field, problem.Errors);
    }

    private sealed class GemFactory : ApiFactory
    {
        public GemQuotes Quotes { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IQuoteProvider>();
                services.AddSingleton<IQuoteProvider>(Quotes);
                services.RemoveAll<IClock>();
                services.AddSingleton<IClock, FixedClock>();
            });
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => new(2025, 7, 15, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class GemQuotes : IQuoteProvider
    {
        public ConcurrentQueue<(string Symbol, string Range)> HistoryCalls { get; } = new();
        public bool MissingBonds { get; set; }
        public DateOnly? BondGap { get; set; }

        public Task<Quote?> GetQuoteAsync(string providerSymbol, CancellationToken ct = default) =>
            throw new InvalidOperationException("Public GEM should use historical closes, not live quotes.");

        public Task<IReadOnlyList<PricePoint>?> GetHistoryAsync(string providerSymbol, string range, CancellationToken ct = default)
        {
            HistoryCalls.Enqueue((providerSymbol, range));
            if (providerSymbol == Bonds && MissingBonds)
                return Task.FromResult<IReadOnlyList<PricePoint>?>(null);

            var points = new List<PricePoint>();
            for (var i = 0; i < 18; i++)
            {
                var month = FirstMonth.AddMonths(i);
                if (providerSymbol == Bonds && month == BondGap) continue;

                var close = providerSymbol switch
                {
                    Us => 100m + 10 * i,
                    ExUs when i == 16 => 300m,
                    ExUs when i == 17 => 330m,
                    ExUs => 100m + 2 * i,
                    Bonds => 100m + i,
                    _ => throw new InvalidOperationException($"Unexpected GEM ticker: {providerSymbol}")
                };
                // Emit the earlier quote last so picking the latest close requires comparing dates.
                points.Add(new(month.AddDays(24), close));
                points.Add(new(month.AddDays(4), 20m));
            }
            points.Add(new(new DateOnly(2025, 7, 10), providerSymbol == Bonds ? 10_000m : 1m));
            return Task.FromResult<IReadOnlyList<PricePoint>?>(points);
        }
    }
}
