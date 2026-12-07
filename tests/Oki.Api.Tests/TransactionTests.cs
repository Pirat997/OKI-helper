using System.Net;
using System.Net.Http.Json;
using Oki.Api.Domain;
using Oki.Api.Portfolio;

namespace Oki.Api.Tests;

public class PortfolioCalculatorTests
{
    private static Transaction Tx(int id, TransactionType type, string date, int? inst = null, decimal? qty = null, decimal? price = null, decimal commission = 0, decimal amount = 0) =>
        new() { Id = id, Type = type, Date = DateOnly.Parse(date), InstrumentId = inst, Quantity = qty, Price = price, Commission = commission, Amount = amount };

    [Fact]
    public void Average_cost_includes_commission_and_weights_buys()
    {
        var s = PortfolioCalculator.Calculate([
            Tx(1, TransactionType.Deposit, "2026-01-01", amount: 10000),
            Tx(2, TransactionType.Buy, "2026-01-02", 1, 10, 100, commission: 5),
            Tx(3, TransactionType.Buy, "2026-01-03", 1, 10, 120, commission: 5),
        ]);
        var p = Assert.Single(s.Positions);
        Assert.Equal(20, p.Quantity);
        Assert.Equal(2210m, p.CostBasis);
        Assert.Equal(110.5m, p.AverageCost);
        Assert.Equal(10000 - 2210m, s.Cash);
    }

    [Fact]
    public void Sell_realizes_pnl_and_keeps_average_cost()
    {
        var s = PortfolioCalculator.Calculate([
            Tx(1, TransactionType.Buy, "2026-01-02", 1, 10, 100),
            Tx(2, TransactionType.Sell, "2026-02-01", 1, 4, 150, commission: 2),
            Tx(3, TransactionType.Dividend, "2026-02-02", 1, amount: 20),
            Tx(4, TransactionType.Fee, "2026-02-03", amount: 3),
        ]);
        Assert.Equal(4 * 150 - 2 - 4 * 100m, s.RealizedPnl);
        var p = Assert.Single(s.Positions);
        Assert.Equal(6, p.Quantity);
        Assert.Equal(100m, p.AverageCost);
        Assert.Equal(20m, s.Dividends);
        Assert.Equal(3m, s.Fees);
        Assert.Equal(-1000 + 598 + 20 - 3m, s.Cash);
    }

    [Fact]
    public void Full_sell_removes_position_and_oversell_throws()
    {
        var closed = PortfolioCalculator.Calculate([
            Tx(1, TransactionType.Buy, "2026-01-02", 1, 5, 10),
            Tx(2, TransactionType.Sell, "2026-01-03", 1, 5, 12),
        ]);
        Assert.Empty(closed.Positions);
        Assert.Throws<OversellException>(() => PortfolioCalculator.Calculate([
            Tx(1, TransactionType.Sell, "2026-01-01", 1, 1, 10),
            Tx(2, TransactionType.Buy, "2026-01-02", 1, 5, 10),
        ]));
    }
}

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
