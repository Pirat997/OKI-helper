using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Oki.Api.Tests;

public class TaxYearConfigTests(SecurityFactory factory) : IClassFixture<SecurityFactory>
{
    private const string ListUrl = "/api/retirement/tax-years";
    private static string AdminUrl(int year) => $"/api/admin/tax-years/{year}";

    private static JsonObject Config(int year, bool revised = false) => new()
    {
        ["year"] = year,
        ["ikeLimit"] = revised ? 32_000.50m : 31_000m,
        ["ikzeLimit"] = revised ? 13_000m : 12_000m,
        ["ikzeSelfEmployedLimit"] = revised ? 19_500m : 18_000m,
        ["okiLimit"] = revised ? 110_000m : 0m,
        ["pitAllowance"] = revised ? 35_000m : 30_000m,
        ["pitThreshold"] = revised ? 150_000m : 130_000m,
        ["pitLowerRate"] = revised ? 0.13m : 0.11m,
        ["pitUpperRate"] = revised ? 0.34m : 0.31m,
        ["belkaRate"] = revised ? 1m : 0m,
        ["ikzeExitRate"] = revised ? 0.09m : 0.08m,
        ["okiTaxRate"] = revised ? 0.009m : 0.008m
    };

    private static async Task<JsonObject[]> ListAsync(HttpClient client)
    {
        using var response = await client.GetAsync(ListUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject[]>())!;
    }

    private static JsonObject Row(JsonObject[] rows, int year) =>
        Assert.Single(rows, row => (int?)row["year"] == year);

    [Fact]
    public async Task Regular_user_can_read_2026_seed_and_provisional_2027()
    {
        var (_, user) = await factory.Users.Value;
        var rows = await ListAsync(user);
        var current = Row(rows, 2026);
        Assert.Equal(28_260m, (decimal)current["ikeLimit"]!);
        Assert.Equal(11_304m, (decimal)current["ikzeLimit"]!);
        Assert.Equal(16_956m, (decimal)current["ikzeSelfEmployedLimit"]!);
        Assert.Equal(0m, (decimal)current["okiLimit"]!);
        Assert.Equal(30_000m, (decimal)current["pitAllowance"]!);
        Assert.Equal(120_000m, (decimal)current["pitThreshold"]!);
        Assert.Equal(0.12m, (decimal)current["pitLowerRate"]!);
        Assert.Equal(0.32m, (decimal)current["pitUpperRate"]!);
        Assert.Equal(0.19m, (decimal)current["belkaRate"]!);
        Assert.Equal(0.10m, (decimal)current["ikzeExitRate"]!);
        var provisional = Row(rows, 2027);
        Assert.True((decimal)provisional["okiLimit"]! > 0m);
        Assert.InRange((decimal)provisional["okiTaxRate"]!, 0m, 1m);
    }

    [Fact]
    public async Task Anonymous_cannot_list_or_write_and_regular_user_cannot_write()
    {
        var (_, user) = await factory.Users.Value;
        using var anonymous = factory.CreateClient();
        using var list = await anonymous.GetAsync(ListUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);

        var config = Config(2030);
        using var anonymousWrite = await anonymous.PutAsJsonAsync(AdminUrl(2030), config);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousWrite.StatusCode);
        using var userWrite = await user.PutAsJsonAsync(AdminUrl(2030), config);
        Assert.Equal(HttpStatusCode.Forbidden, userWrite.StatusCode);
        Assert.DoesNotContain(await ListAsync(user), row => (int?)row["year"] == 2030);
    }

    [Fact]
    public async Task Admin_can_insert_then_replace_a_full_config_visible_to_regular_users()
    {
        var (admin, user) = await factory.Users.Value;
        const int year = 2029;
        Assert.DoesNotContain(await ListAsync(admin), row => (int?)row["year"] == year);
        foreach (var config in new[] { Config(year), Config(year, revised: true) })
        {
            using var response = await admin.PutAsJsonAsync(AdminUrl(year), config);
            response.EnsureSuccessStatusCode();
            var actual = Row(await ListAsync(user), year);
            foreach (var (key, value) in config)
                Assert.True(JsonNode.DeepEquals(value, actual[key]), $"Unexpected value for '{key}': {actual[key]}");
        }
    }

    public static TheoryData<string, decimal> InvalidUpdates()
    {
        var cases = new TheoryData<string, decimal>
        {
            { "year", 2032 }, { "pitAllowance", -1 }, { "pitThreshold", -1 },
            { "pitThreshold", 34_999 } // Revised allowance is 35,000.
        };
        foreach (var limit in new[] { "ikeLimit", "ikzeLimit", "ikzeSelfEmployedLimit", "okiLimit" })
            cases.Add(limit, -1);
        foreach (var rate in new[] { "pitLowerRate", "pitUpperRate", "belkaRate", "ikzeExitRate", "okiTaxRate" })
        {
            cases.Add(rate, -0.01m);
            cases.Add(rate, 1.01m);
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(InvalidUpdates))]
    public async Task Invalid_admin_update_returns_400_without_changing_config(string field, decimal invalid)
    {
        var (admin, user) = await factory.Users.Value;
        const int year = 2031;
        using var setup = await admin.PutAsJsonAsync(AdminUrl(year), Config(year));
        setup.EnsureSuccessStatusCode();
        var before = Row(await ListAsync(user), year);

        var update = Config(year, revised: true);
        update[field] = invalid;
        using var response = await admin.PutAsJsonAsync(AdminUrl(year), update);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var after = await ListAsync(user);
        Assert.True(JsonNode.DeepEquals(before, Row(after, year)));
        Assert.DoesNotContain(after, row => (int?)row["year"] == 2032);
    }

    [Fact]
    public async Task Admin_cannot_insert_an_incomplete_config()
    {
        var (admin, user) = await factory.Users.Value;
        const int year = 2033;
        var config = Config(year);
        config.Remove("okiLimit"); // Missing is not the same as an explicit zero limit.
        using var response = await admin.PutAsJsonAsync(AdminUrl(year), config);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(await ListAsync(user), row => (int?)row["year"] == year);
    }
}
