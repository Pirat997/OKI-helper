using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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
    private record TxPage(List<Tx> Items, int Total);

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
        Assert.Equal(2, (await u1.GetFromJsonAsync<TxPage>(url))!.Items.Count);
        Assert.Equal(HttpStatusCode.NoContent, (await u1.DeleteAsync($"{url}/{buyId}")).StatusCode);
    }

    [Fact]
    public async Task Transaction_can_be_edited_with_oversell_revalidation()
    {
        var u1 = await f.LoginAsync("txedit@test.pl");
        var acc = await (await u1.PostAsJsonAsync("/api/accounts", new { type = "Brokerage", name = "Maklerski" })).Content.ReadFromJsonAsync<Acc>();
        var inst = await (await u1.PostAsJsonAsync("/api/instruments", new { symbol = "TXE", name = "Tx Edit", market = "GPW", type = "Stock", currency = "PLN" })).Content.ReadFromJsonAsync<Inst>();
        var url = $"/api/accounts/{acc!.Id}/transactions";

        await u1.PostAsJsonAsync(url, new { type = "Deposit", date = "2026-01-01", amount = 1000 });
        var buy = await u1.PostAsJsonAsync(url, new { type = "Buy", date = "2026-01-02", instrumentId = inst!.Id, quantity = 10, price = 10 });
        var buyId = (await buy.Content.ReadFromJsonAsync<Created>())!.Id;
        var sellRes = await u1.PostAsJsonAsync(url, new { type = "Sell", date = "2026-01-03", instrumentId = inst.Id, quantity = 10, price = 12 });
        Assert.Equal(HttpStatusCode.Created, sellRes.StatusCode);

        // Lowering the original buy quantity below what was later sold must be rejected.
        var badEdit = await u1.PutAsJsonAsync($"{url}/{buyId}", new { type = "Buy", date = "2026-01-02", instrumentId = inst.Id, quantity = 5, price = 10 });
        Assert.Equal(HttpStatusCode.Conflict, badEdit.StatusCode);

        var goodEdit = await u1.PutAsJsonAsync($"{url}/{buyId}", new { type = "Buy", date = "2026-01-02", instrumentId = inst.Id, quantity = 10, price = 11 });
        Assert.Equal(HttpStatusCode.OK, goodEdit.StatusCode);
    }

    [Fact]
    public async Task Transactions_support_new_types_pagination_and_filters()
    {
        var u1 = await f.LoginAsync("txnew@test.pl");
        var acc = await (await u1.PostAsJsonAsync("/api/accounts", new { type = "Cash", name = "Savings" })).Content.ReadFromJsonAsync<Acc>();
        var url = $"/api/accounts/{acc!.Id}/transactions";

        Assert.Equal(HttpStatusCode.Created, (await u1.PostAsJsonAsync(url, new { type = "Deposit", date = "2026-01-01", amount = 1000 })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await u1.PostAsJsonAsync(url, new { type = "Interest", date = "2026-02-01", amount = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await u1.PostAsJsonAsync(url, new { type = "Tax", date = "2026-02-02", amount = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await u1.PostAsJsonAsync(url, new { type = "TransferOut", date = "2026-02-03", amount = 100 })).StatusCode);

        var summary = await u1.GetFromJsonAsync<JsonElement>($"/api/accounts/{acc.Id}/summary");
        Assert.Equal(904m, summary.GetProperty("cash").GetDecimal());

        var page1 = await u1.GetFromJsonAsync<TxPage>($"{url}?pageSize=2");
        Assert.Equal(2, page1!.Items.Count);
        Assert.Equal(4, page1.Total);

        var filtered = await u1.GetFromJsonAsync<TxPage>($"{url}?type=Interest");
        Assert.Single(filtered!.Items);
    }

    // Second account of the same taxable type is allowed (only IKE/IKZE/OKI are capped at one per user).
    [Fact]
    public async Task Brokerage_and_cash_accounts_allow_multiple_per_user()
    {
        var u1 = await f.LoginAsync("multi@test.pl");
        Assert.Equal(HttpStatusCode.Created, (await u1.PostAsJsonAsync("/api/accounts", new { type = "Brokerage", name = "XTB" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await u1.PostAsJsonAsync("/api/accounts", new { type = "Brokerage", name = "Another broker" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await u1.PostAsJsonAsync("/api/accounts", new { type = "IKE", name = "My IKE" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await u1.PostAsJsonAsync("/api/accounts", new { type = "IKE", name = "Second IKE" })).StatusCode);
    }
}

