using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Oki.Api.Tests;

public class ValuationApiTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private record Acc(int Id);
    private record Inst(int Id);

    [Fact]
    public async Task Account_valuation_reports_market_value_and_unrealized_pnl()
    {
        var u1 = await f.LoginAsync("val1@test.pl");
        var acc = await (await u1.PostAsJsonAsync("/api/accounts", new { type = "Brokerage", name = "XTB" })).Content.ReadFromJsonAsync<Acc>();
        // FakeQuotes resolves any provider symbol to price 110 (previous close 100), except "AAPL".
        var inst = await (await u1.PostAsJsonAsync("/api/instruments", new { symbol = "VAL", name = "Valuation Co", market = "GPW", type = "Stock", currency = "PLN" })).Content.ReadFromJsonAsync<Inst>();
        var txUrl = $"/api/accounts/{acc!.Id}/transactions";
        await u1.PostAsJsonAsync(txUrl, new { type = "Deposit", date = "2026-01-01", amount = 2000 });
        await u1.PostAsJsonAsync(txUrl, new { type = "Buy", date = "2026-01-02", instrumentId = inst!.Id, quantity = 10, price = 100 });

        var res = await u1.GetAsync($"/api/accounts/{acc.Id}/valuation");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1100m, json.GetProperty("marketValue").GetDecimal());
        Assert.Equal(100m, json.GetProperty("unrealizedPnl").GetDecimal());
        var position = json.GetProperty("positions")[0];
        Assert.Equal("VAL", position.GetProperty("symbol").GetString());
        Assert.Equal(10m, position.GetProperty("changePercent").GetDecimal());
    }

    [Fact]
    public async Task Fx_and_market_refresh_persist_rates_bars_and_snapshots()
    {
        var u = await f.LoginAsync("phase3@test.pl");
        var acc = await (await u.PostAsJsonAsync("/api/accounts", new { type = "Brokerage", name = "FX", currency = "PLN" })).Content.ReadFromJsonAsync<Acc>();
        var inst = await (await u.PostAsJsonAsync("/api/instruments", new { symbol = "PH3", name = "Phase Three", market = "US", type = "Stock", currency = "USD" })).Content.ReadFromJsonAsync<Inst>();
        var txUrl = $"/api/accounts/{acc!.Id}/transactions";
        await u.PostAsJsonAsync(txUrl, new { type = "Deposit", date = "2026-01-01", amount = 1000, currency = "USD", fxRate = 4m });
        await u.PostAsJsonAsync(txUrl, new { type = "Buy", date = "2026-01-02", instrumentId = inst!.Id, quantity = 2, price = 50, currency = "USD", fxRate = 4m });

        var refresh = await u.PostAsync("/api/market/refresh", null);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);

        var snapshots = await u.GetAsync($"/api/accounts/{acc.Id}/snapshots?days=365");
        Assert.Equal(HttpStatusCode.OK, snapshots.StatusCode);
        var list = await snapshots.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(list.GetArrayLength() >= 1);

        var dbScope = f.Services.CreateScope();
        var db = dbScope.ServiceProvider.GetRequiredService<Oki.Infrastructure.Persistence.AppDbContext>();
        Assert.True(await db.FxRates.AnyAsync(r => r.Currency == "USD" && r.Mid == 4m));
        Assert.True(await db.PriceBars.AnyAsync(p => p.InstrumentId == inst.Id));
        Assert.True(await db.PortfolioSnapshots.AnyAsync(s => s.AccountId == acc.Id));
    }

    [Fact]
    public async Task Dashboard_aggregates_across_accounts_and_is_isolated_per_user()
    {
        var u1 = await f.LoginAsync("dash1@test.pl");
        var u2 = await f.LoginAsync("dash2@test.pl");
        var acc1 = await (await u1.PostAsJsonAsync("/api/accounts", new { type = "Brokerage", name = "A" })).Content.ReadFromJsonAsync<Acc>();
        var acc2 = await (await u1.PostAsJsonAsync("/api/accounts", new { type = "Cash", name = "B" })).Content.ReadFromJsonAsync<Acc>();
        await u1.PostAsJsonAsync($"/api/accounts/{acc1!.Id}/transactions", new { type = "Deposit", date = "2026-01-01", amount = 1000 });
        await u1.PostAsJsonAsync($"/api/accounts/{acc2!.Id}/transactions", new { type = "Deposit", date = "2026-01-01", amount = 500 });
        await u2.PostAsJsonAsync("/api/accounts", new { type = "Brokerage", name = "Other" });

        var dash = await u1.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(1500m, dash.GetProperty("totalCash").GetDecimal());
        Assert.Equal(2, dash.GetProperty("accounts").GetArrayLength());
    }
}
