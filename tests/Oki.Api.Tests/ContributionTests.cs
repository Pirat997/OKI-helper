using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace Oki.Api.Tests;

public class ContributionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/retirement/contributions";
    private record Created(int Id);
    private record Row(int AccountId, string AccountName, string AccountType, int Year,
        [property: JsonRequired] decimal Contributed, [property: JsonRequired] decimal? Limit);

    private static async Task<int> CreateAsync(HttpClient client, string path, object payload)
    {
        using var response = await client.PostAsJsonAsync(path, payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Created>())!.Id;
    }

    private static string Transactions(int account) => $"/api/accounts/{account}/transactions";
    private static async Task<Row[]> RowsAsync(HttpClient client, bool selfEmployed = false) =>
        (await client.GetFromJsonAsync<Row[]>($"{Url}?selfEmployed={(selfEmployed ? "true" : "false")}"))!;

    [Fact]
    public async Task Contributions_require_authentication()
    {
        using var anonymous = factory.CreateClient();
        using var response = await anonymous.GetAsync($"{Url}?selfEmployed=false");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Only_owned_capped_accounts_have_rows_even_when_no_deposits_exist()
    {
        using var other = await factory.LoginAsync("other-limits@test.pl");
        using var owner = await factory.LoginAsync("own-limits@test.pl");
        var foreign = await CreateAsync(other, "/api/accounts", new { type = "IKE", name = "Pension" });
        await CreateAsync(other, Transactions(foreign), new { type = "Deposit", date = "2026-03-01", amount = 999 });
        Assert.Empty(await RowsAsync(owner));

        var ike = await CreateAsync(owner, "/api/accounts", new { type = "IKE", name = "Pension" });
        var ikze = await CreateAsync(owner, "/api/accounts", new { type = "IKZE", name = "Work pension" });
        var oki = await CreateAsync(owner, "/api/accounts", new { type = "OKI", name = "Savings" });
        foreach (var type in new[] { "Brokerage", "Cash" })
        {
            var taxable = await CreateAsync(owner, "/api/accounts", new { type, name = type });
            await CreateAsync(owner, Transactions(taxable), new { type = "Deposit", date = "2025-03-01", amount = 10 });
        }

        var configs = (await owner.GetFromJsonAsync<Config[]>("/api/retirement/tax-years"))!;
        foreach (var selfEmployed in new[] { false, true })
        {
            var rows = await RowsAsync(owner, selfEmployed);
            Assert.Equal(3 * configs.Length, rows.Length);
            foreach (var config in configs)
            {
                Assert.Contains(new Row(ike, "Pension", "IKE", config.Year, 0, config.IkeLimit), rows);
                Assert.Contains(new Row(ikze, "Work pension", "IKZE", config.Year, 0,
                    selfEmployed ? config.IkzeSelfEmployedLimit : config.IkzeLimit), rows);
                Assert.Contains(new Row(oki, "Savings", "OKI", config.Year, 0, config.OkiLimit), rows);
            }
        }
    }

    private record Config(int Year, decimal IkeLimit, decimal IkzeLimit, decimal IkzeSelfEmployedLimit, decimal OkiLimit);

    [Fact]
    public async Task Only_deposits_count_at_transaction_fx_and_edits_and_deletes_correct_the_original_year()
    {
        using var owner = await factory.LoginAsync("deposit-limits@test.pl");
        var account = await CreateAsync(owner, "/api/accounts", new { type = "IKE", name = "Retirement", currency = "EUR" });
        var path = Transactions(account);
        await CreateAsync(owner, path, new { type = "Deposit", date = "2026-01-02", amount = 28_260, currency = "PLN", fxRate = 2 });
        var id = await CreateAsync(owner, path, new { type = "Deposit", date = "2026-12-31", amount = 10, currency = "USD", fxRate = 3.75m });
        foreach (var type in new[] { "Withdrawal", "TransferIn", "TransferOut", "Interest" })
            await CreateAsync(owner, path, new { type, date = "2026-12-31", amount = type.Length });
        await CreateAsync(owner, path, new { type = "TransferIn", date = "2024-12-31", amount = 50 });

        Row In2026(decimal amount) => new(account, "Retirement", "IKE", 2026, amount, 28_260);
        var rows = await RowsAsync(owner);
        Assert.Equal(In2026(28_297.50m), Assert.Single(rows, r => r.Year == 2026));
        Assert.DoesNotContain(rows, r => r.Year == 2024);

        using var edit = await owner.PutAsJsonAsync($"{path}/{id}", new
        {
            type = "Deposit", date = "2025-12-31", amount = 12.5m, currency = "USD", fxRate = 4.2m
        });
        edit.EnsureSuccessStatusCode();
        rows = await RowsAsync(owner);
        Assert.Equal(In2026(28_260), Assert.Single(rows, r => r.Year == 2026));
        Assert.Equal(new Row(account, "Retirement", "IKE", 2025, 52.50m, null), Assert.Single(rows, r => r.Year == 2025));

        using var delete = await owner.DeleteAsync($"{path}/{id}");
        delete.EnsureSuccessStatusCode();
        rows = await RowsAsync(owner);
        Assert.DoesNotContain(rows, r => r.Year == 2025);
        Assert.Equal(In2026(28_260), Assert.Single(rows, r => r.Year == 2026));
    }
}
