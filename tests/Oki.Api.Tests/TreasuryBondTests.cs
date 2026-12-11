using System.Net;
using System.Net.Http.Json;

namespace Oki.Api.Tests;

public class TreasuryBondTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Holdings = "/api/treasury-bonds/holdings";
    private const string Calculate = "/api/treasury-bonds/calculate";

    private record Created(int Id);
    private record Payment(string Date, string Kind, decimal Amount);
    private record Valuation(string MaturityDate, string AsOf, decimal Principal, decimal CurrentValue,
        decimal PaidCoupons, decimal EarlyRedemptionValue, Payment[] Calendar);
    private record Holding(int Id, int AccountId, string Series, string PurchaseDate, int Quantity,
        decimal FirstRatePercent, decimal MarginPercent, decimal IndexRatePercent, decimal FeePerBond, Valuation Valuation);
    private record Transactions(int Total, Created[] Items);
    private record Summary(decimal Cash);

    private static Dictionary<string, object> Terms(int? accountId = null, int quantity = 2)
    {
        Dictionary<string, object> body = new()
        {
            ["series"] = "COI", ["purchaseDate"] = "2020-01-15", ["quantity"] = quantity,
            ["firstRatePercent"] = 5, ["marginPercent"] = 1, ["indexRatePercent"] = 3, ["feePerBond"] = 2
        };
        if (accountId.HasValue) body["accountId"] = accountId.Value;
        return body;
    }

    private static async Task<int> CreateAccount(HttpClient client, string type)
    {
        var response = await client.PostAsJsonAsync("/api/accounts", new { type, name = type });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Created>())!.Id;
    }

    private static async Task<Holding> CreateHolding(HttpClient client, int account)
    {
        var response = await client.PostAsJsonAsync(Holdings, Terms(account));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Holding>())!;
    }

    [Fact]
    public async Task All_bond_endpoints_require_login()
    {
        using var client = factory.CreateClient();
        var item = $"{Holdings}/1";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Holdings)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(item)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Holdings, Terms(1))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync(item, Terms(1))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync(item)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Calculate, Terms())).StatusCode);
    }

    [Fact]
    public async Task Holding_crud_and_coupon_valuation_leave_existing_ledger_untouched()
    {
        using var client = await factory.LoginAsync("bond-crud@test.pl");
        var account = await CreateAccount(client, "IKE");
        var accountUrl = $"/api/accounts/{account}";
        var deposit = await client.PostAsJsonAsync($"{accountUrl}/transactions",
            new { type = "Deposit", date = "2020-01-01", amount = 1000 });
        Assert.Equal(HttpStatusCode.Created, deposit.StatusCode);
        var depositId = (await deposit.Content.ReadFromJsonAsync<Created>())!.Id;

        async Task AssertLedgerUnchanged()
        {
            var ledger = await client.GetFromJsonAsync<Transactions>($"{accountUrl}/transactions");
            Assert.Equal(1, ledger!.Total);
            Assert.Equal(depositId, Assert.Single(ledger.Items).Id);
            Assert.Equal(1000m, (await client.GetFromJsonAsync<Summary>($"{accountUrl}/summary"))!.Cash);
        }

        var created = await CreateHolding(client, account);
        var item = $"{Holdings}/{created.Id}";
        var holding = await client.GetFromJsonAsync<Holding>(item);
        Assert.Equal((created.Id, account, "COI", "2020-01-15", 2),
            (holding!.Id, holding.AccountId, holding.Series, holding.PurchaseDate, holding.Quantity));
        Assert.Equal((5m, 1m, 3m, 2m),
            (holding.FirstRatePercent, holding.MarginPercent, holding.IndexRatePercent, holding.FeePerBond));

        var listed = Assert.Single((await client.GetFromJsonAsync<Holding[]>($"{Holdings}?asOf=2021-01-15"))!);
        Assert.Equal(created.Id, listed.Id);
        var value = listed.Valuation;
        Assert.Equal("2021-01-15", value.AsOf);
        Assert.Equal("2024-01-15", value.MaturityDate);
        Assert.Equal(200m, value.Principal);
        Assert.Equal(10m, value.PaidCoupons);
        Assert.Contains(new Payment("2022-01-15", "Coupon", 8m), value.Calendar);
        await AssertLedgerUnchanged();

        (await client.PutAsJsonAsync(item, Terms(account, quantity: 3))).EnsureSuccessStatusCode();
        var updated = await client.GetFromJsonAsync<Holding>(item);
        Assert.Equal(3, updated!.Quantity);
        Assert.Equal(300m, updated.Valuation.Principal);
        await AssertLedgerUnchanged();

        (await client.DeleteAsync(item)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(item)).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<Holding[]>(Holdings))!);
        await AssertLedgerUnchanged();
    }

    [Fact]
    public async Task Foreign_holdings_and_accounts_cannot_be_read_modified_or_reassigned()
    {
        using var owner = await factory.LoginAsync("bond-owner@test.pl");
        using var other = await factory.LoginAsync("bond-other@test.pl");
        var ike = await CreateAccount(owner, "IKE");
        var ikze = await CreateAccount(other, "IKZE");
        var owned = await CreateHolding(owner, ike);
        var foreign = await CreateHolding(other, ikze);
        var item = $"{Holdings}/{owned.Id}";

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(item)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(Holdings, Terms(ike))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync(item, Terms(ikze, 9))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutAsJsonAsync(item, Terms(ikze, 9))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync(item)).StatusCode);

        var unchanged = Assert.Single((await owner.GetFromJsonAsync<Holding[]>(Holdings))!);
        Assert.Equal((owned.Id, ike, 2), (unchanged.Id, unchanged.AccountId, unchanged.Quantity));
        Assert.Equal(foreign.Id, Assert.Single((await other.GetFromJsonAsync<Holding[]>(Holdings))!).Id);
    }

    [Theory]
    [InlineData("Brokerage")]
    [InlineData("Cash")]
    [InlineData("OKI")]
    public async Task Ineligible_accounts_cannot_receive_holdings(string type)
    {
        using var client = await factory.LoginAsync($"bond-type-{type}@test.pl");
        var eligible = await CreateAccount(client, "IKZE");
        var ineligible = await CreateAccount(client, type);
        var holding = await CreateHolding(client, eligible);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Holdings, Terms(ineligible))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PutAsJsonAsync($"{Holdings}/{holding.Id}", Terms(ineligible))).StatusCode);
        var listed = Assert.Single((await client.GetFromJsonAsync<Holding[]>(Holdings))!);
        Assert.Equal((holding.Id, eligible), (listed.Id, listed.AccountId));

        // Account type is editable; eligibility must be checked when reading the list too.
        (await client.PutAsJsonAsync($"/api/accounts/{eligible}", new { type = "Cash", name = "Changed" })).EnsureSuccessStatusCode();
        Assert.Empty((await client.GetFromJsonAsync<Holding[]>(Holdings))!);
    }

    [Theory]
    [InlineData("series", "UNKNOWN")]
    [InlineData("quantity", 0)]
    [InlineData("purchaseDate", "not-a-date")]
    [InlineData("feePerBond", -1)]
    public async Task Invalid_terms_are_rejected_without_changing_holdings(string field, object invalidValue)
    {
        using var client = await factory.LoginAsync($"bond-invalid-{field}@test.pl");
        var account = await CreateAccount(client, "IKE");
        var original = await CreateHolding(client, account);
        var body = Terms();
        body[field] = invalidValue;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Calculate, body)).StatusCode);
        body["accountId"] = account;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Holdings, body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PutAsJsonAsync($"{Holdings}/{original.Id}", body)).StatusCode);
        var listed = Assert.Single((await client.GetFromJsonAsync<Holding[]>(Holdings))!);
        Assert.Equal((original.Id, "COI", 2, "2020-01-15", 2m),
            (listed.Id, listed.Series, listed.Quantity, listed.PurchaseDate, listed.FeePerBond));
    }

    [Fact]
    public async Task Calculator_compounds_TOS_until_maturity_without_creating_a_holding()
    {
        using var client = await factory.LoginAsync("bond-maturity@test.pl");
        var terms = Terms();
        terms["series"] = "TOS";
        terms["firstRatePercent"] = 10;

        var defaultDate = await client.PostAsJsonAsync(Calculate, terms);
        Assert.Equal(HttpStatusCode.OK, defaultDate.StatusCode);
        Assert.Equal(200m, (await defaultDate.Content.ReadFromJsonAsync<Valuation>())!.Principal);

        async Task<Valuation> CalculateOn(string date)
        {
            terms["asOf"] = date;
            var response = await client.PostAsJsonAsync(Calculate, terms);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<Valuation>())!;
        }

        var firstYear = await CalculateOn("2021-01-15");
        Assert.Equal(220m, firstYear.CurrentValue);
        Assert.Equal(216m, firstYear.EarlyRedemptionValue);
        Assert.Equal(new Payment("2023-01-15", "Maturity", 266.20m), Assert.Single(firstYear.Calendar));

        var maturity = await CalculateOn("2023-01-15");
        Assert.Equal("2023-01-15", maturity.MaturityDate);
        Assert.Equal(266.20m, maturity.CurrentValue);
        Assert.Equal(0m, maturity.PaidCoupons);
        Assert.Equal(maturity.CurrentValue, maturity.EarlyRedemptionValue);
        Assert.Equal(maturity.CurrentValue, (await CalculateOn("2024-01-15")).CurrentValue);
        Assert.Empty((await client.GetFromJsonAsync<Holding[]>(Holdings))!);
    }
}
