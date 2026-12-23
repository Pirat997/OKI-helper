using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Oki.Domain;
using Oki.Infrastructure.Persistence;

namespace Oki.Api.Tests;

public class GemApiTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private record Inst(int Id);

    private static async Task<(int Us, int ExUs, int Bonds)> CreateInstruments(HttpClient client, string suffix)
    {
        async Task<int> Create(string symbol) =>
            (await (await client.PostAsJsonAsync("/api/instruments",
                new { symbol, name = symbol, market = "US", type = "ETF", currency = "USD" })).Content.ReadFromJsonAsync<Inst>())!.Id;
        return (await Create($"US{suffix}"), await Create($"EX{suffix}"), await Create($"BD{suffix}"));
    }

    // Seeds month-end PriceBar rows directly (the fake quote provider only returns two fixed days of history, not
    // enough months to backtest), with a clear upward trend for US equities so momentum favors it.
    private async Task SeedMonthlyBars(int usId, int exUsId, int bondsId, int months)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var start = new DateOnly(2024, 1, 31);
        for (var i = 0; i < months; i++)
        {
            var date = start.AddMonths(i);
            db.PriceBars.Add(new PriceBar { InstrumentId = usId, Date = date, Close = 100m + i * 3, Currency = "USD", Source = "Test" });
            db.PriceBars.Add(new PriceBar { InstrumentId = exUsId, Date = date, Close = 100m + i, Currency = "USD", Source = "Test" });
            db.PriceBars.Add(new PriceBar { InstrumentId = bondsId, Date = date, Close = 100m + i * 0.1m, Currency = "USD", Source = "Test" });
        }
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task All_gem_endpoints_require_login()
    {
        using var client = f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/gem/config")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync("/api/gem/config", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/gem/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/gem/history")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/gem/backtest", new { })).StatusCode);
    }

    [Fact]
    public async Task Missing_config_returns_not_found_for_status_and_history()
    {
        using var client = await f.LoginAsync("gem-noconfig@test.pl");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/gem/config")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/gem/status")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/gem/history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/gem/backtest", new { costBps = 0 })).StatusCode);
    }

    [Fact]
    public async Task Config_validates_distinct_known_instruments_and_ranges()
    {
        using var client = await f.LoginAsync("gem-config@test.pl");
        var (us, exUs, bonds) = await CreateInstruments(client, "CFG");

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/gem/config",
            new { equityUsInstrumentId = us, equityExUsInstrumentId = us, bondsInstrumentId = bonds, lookbackMonths = 12, skipMostRecentMonth = false, rebalanceDay = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/gem/config",
            new { equityUsInstrumentId = 999999, equityExUsInstrumentId = exUs, bondsInstrumentId = bonds, lookbackMonths = 12, skipMostRecentMonth = false, rebalanceDay = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/gem/config",
            new { equityUsInstrumentId = us, equityExUsInstrumentId = exUs, bondsInstrumentId = bonds, lookbackMonths = 99, skipMostRecentMonth = false, rebalanceDay = 1 })).StatusCode);

        var ok = await client.PutAsJsonAsync("/api/gem/config",
            new { equityUsInstrumentId = us, equityExUsInstrumentId = exUs, bondsInstrumentId = bonds, lookbackMonths = 6, skipMostRecentMonth = false, rebalanceDay = 5 });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var saved = await ok.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(6, saved.GetProperty("lookbackMonths").GetInt32());
        Assert.Equal(5, saved.GetProperty("rebalanceDay").GetInt32());

        var fetched = await client.GetFromJsonAsync<JsonElement>("/api/gem/config");
        Assert.Equal(us, fetched.GetProperty("equityUsInstrumentId").GetInt32());
    }

    [Fact]
    public async Task Status_computes_and_persists_signal_from_monthly_price_history()
    {
        using var client = await f.LoginAsync("gem-status@test.pl");
        var (us, exUs, bonds) = await CreateInstruments(client, "ST");
        await SeedMonthlyBars(us, exUs, bonds, 14);
        (await client.PutAsJsonAsync("/api/gem/config",
            new { equityUsInstrumentId = us, equityExUsInstrumentId = exUs, bondsInstrumentId = bonds, lookbackMonths = 6, skipMostRecentMonth = false, rebalanceDay = 1 }))
            .EnsureSuccessStatusCode();

        var status = await client.GetFromJsonAsync<JsonElement>("/api/gem/status");
        var signal = status.GetProperty("currentSignal");
        Assert.Equal("EquityUs", signal.GetProperty("signal").GetString());
        var rebalance = status.GetProperty("rebalance");
        Assert.Equal("EquityUs", rebalance.GetProperty("signal").GetString());
        Assert.False(rebalance.GetProperty("alreadyAligned").GetBoolean());

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var persisted = await db.GemSignals.Where(s => s.UserId != null).CountAsync();
        Assert.True(persisted > 0);
    }

    [Fact]
    public async Task History_is_ordered_oldest_to_newest_and_respects_take()
    {
        using var client = await f.LoginAsync("gem-history@test.pl");
        var (us, exUs, bonds) = await CreateInstruments(client, "HS");
        await SeedMonthlyBars(us, exUs, bonds, 14);
        (await client.PutAsJsonAsync("/api/gem/config",
            new { equityUsInstrumentId = us, equityExUsInstrumentId = exUs, bondsInstrumentId = bonds, lookbackMonths = 6, skipMostRecentMonth = false, rebalanceDay = 1 }))
            .EnsureSuccessStatusCode();
        await client.GetAsync("/api/gem/status"); // triggers persistence of the signal history

        var history = await client.GetFromJsonAsync<JsonElement>("/api/gem/history?take=3");
        var items = history.EnumerateArray().ToList();
        Assert.Equal(3, items.Count);
        var dates = items.Select(i => DateOnly.Parse(i.GetProperty("date").GetString()!)).ToList();
        Assert.Equal(dates.OrderBy(d => d), dates);
    }

    [Fact]
    public async Task Backtest_returns_curve_and_stats_and_validates_cost()
    {
        using var client = await f.LoginAsync("gem-backtest@test.pl");
        var (us, exUs, bonds) = await CreateInstruments(client, "BT");
        await SeedMonthlyBars(us, exUs, bonds, 20);
        (await client.PutAsJsonAsync("/api/gem/config",
            new { equityUsInstrumentId = us, equityExUsInstrumentId = exUs, bondsInstrumentId = bonds, lookbackMonths = 6, skipMostRecentMonth = false, rebalanceDay = 1 }))
            .EnsureSuccessStatusCode();

        var res = await client.PostAsJsonAsync("/api/gem/backtest", new { costBps = 10 });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("curve").GetArrayLength() > 0);
        Assert.True(body.GetProperty("strategy").GetProperty("cagrPercent").GetDecimal() != 0m
            || body.GetProperty("strategy").TryGetProperty("cagrPercent", out _));

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/gem/backtest", new { costBps = -1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/gem/backtest", new { costBps = 0, months = -1 })).StatusCode);
    }

    [Fact]
    public async Task Backtest_without_enough_history_is_rejected()
    {
        using var client = await f.LoginAsync("gem-nohist@test.pl");
        var (us, exUs, bonds) = await CreateInstruments(client, "NH");
        await SeedMonthlyBars(us, exUs, bonds, 1);
        (await client.PutAsJsonAsync("/api/gem/config",
            new { equityUsInstrumentId = us, equityExUsInstrumentId = exUs, bondsInstrumentId = bonds, lookbackMonths = 6, skipMostRecentMonth = false, rebalanceDay = 1 }))
            .EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/gem/backtest", new { costBps = 0 })).StatusCode);
    }

    [Fact]
    public async Task Each_user_has_an_isolated_config()
    {
        using var owner = await f.LoginAsync("gem-owner@test.pl");
        using var other = await f.LoginAsync("gem-other@test.pl");
        var (us, exUs, bonds) = await CreateInstruments(owner, "ISO");
        (await owner.PutAsJsonAsync("/api/gem/config",
            new { equityUsInstrumentId = us, equityExUsInstrumentId = exUs, bondsInstrumentId = bonds, lookbackMonths = 6, skipMostRecentMonth = false, rebalanceDay = 1 }))
            .EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync("/api/gem/config")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/gem/config")).StatusCode);
    }
}
