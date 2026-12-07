using System.Net;
using System.Net.Http.Json;
using Oki.Domain;
using Oki.Domain.Portfolio;

namespace Oki.Api.Tests;

public class TransactionApiTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private record Created(int Id);
    private record Acc(int Id);
    private record Inst(int Id);
    private record Pos(string Symbol, decimal Quantity, decimal AverageCost);
    private record Summary(decimal Cash, List<Pos> Positions);
    private record Tx(int Id, string Type, string? Symbol);

    [Fact]
    public async Task Transactions_flow_isolation_and_validation()
    {
        var u1 = await f.LoginAsync("tx1@test.pl");
        var u2 = await f.LoginAsync("tx2@test.pl");
        var acc = await (await u1.PostAsJsonAsync("/api/accounts", new { type = "IKE", name = "IKE" })).Content.ReadFromJsonAsync<Acc>();
        var inst = await (await u1.PostAsJsonAsync("/api/instruments", new { symbol = "TXA", name = "Tx A", market = "GPW", type = "Stock", currency = "PLN" })).Content.ReadFromJsonAsync<Inst>();
        var url = $"/api/accounts/{acc!.Id}/transactions";

        Assert.Equal(HttpStatusCode.Created, (await u1.PostAsJsonAsync(url, new { type = "Deposit", date = "2026-01-01", amount = 1000 })).StatusCode);
        var buy = await u1.PostAsJsonAsync(url, new { type = "Buy", date = "2026-01-02", instrumentId = inst!.Id, quantity = 5, price = 100, commission = 1 });
        Assert.Equal(HttpStatusCode.Created, buy.StatusCode);
        var buyId = (await buy.Content.ReadFromJsonAsync<Created>())!.Id;

        Assert.Equal(HttpStatusCode.Conflict, (await u1.PostAsJsonAsync(url, new { type = "Sell", date = "2026-01-03", instrumentId = inst.Id, quantity = 6, price = 100 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await u1.PostAsJsonAsync(url, new { type = "Buy", date = "2026-01-03", quantity = 1, price = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await u1.PostAsJsonAsync(url, new { type = "Deposit", date = "2026-01-03", amount = 0 })).StatusCode);

        var s = await u1.GetFromJsonAsync<Summary>($"/api/accounts/{acc.Id}/summary");
        Assert.Equal(499m, s!.Cash);
        Assert.Equal("TXA", Assert.Single(s.Positions).Symbol);
        Assert.Equal(100.2m, s.Positions[0].AverageCost);

        Assert.Equal(HttpStatusCode.NotFound, (await u2.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await u2.PostAsJsonAsync(url, new { type = "Deposit", date = "2026-01-01", amount = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await u2.GetAsync($"/api/accounts/{acc.Id}/summary")).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await u1.DeleteAsync($"/api/instruments/{inst.Id}")).StatusCode);
        Assert.Equal(2, (await u1.GetFromJsonAsync<List<Tx>>(url))!.Count);
        Assert.Equal(HttpStatusCode.NoContent, (await u1.DeleteAsync($"{url}/{buyId}")).StatusCode);
    }
}

