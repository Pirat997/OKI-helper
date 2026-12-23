using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Oki.Infrastructure.Persistence;
using Oki.Infrastructure.Security;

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

    private static void AssertEmploymentDefaults(JsonObject row)
    {
        Assert.Equal(0.1126m, (decimal)row["zusPensionDisabilityRate"]!);
        Assert.Equal(0.0245m, (decimal)row["zusSicknessRate"]!);
        Assert.Equal(282_600m, (decimal)row["zusAnnualCap"]!);
        Assert.Equal(3_000m, (decimal)row["employmentKup"]!);
        Assert.Equal(85_528m, (decimal)row["youngReliefLimit"]!);
    }

    private static void AssertConfig(JsonObject expected, JsonObject actual)
    {
        foreach (var (key, value) in expected)
            Assert.True(JsonNode.DeepEquals(value, actual[key]), $"Unexpected value for '{key}': {actual[key]}");
    }

    [Fact]
    public async Task Migration_backfills_custom_year_without_overwriting_existing_settings()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=:memory:").Options, new AesGcmEncryptor(Convert.ToBase64String(new byte[32])));
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261211164602_Phase9aPitLinearRate");
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO TaxYearConfigs (Year, IkeLimit, IkzeLimit, IkzeSelfEmployedLimit, OkiLimit,
                PitAllowance, PitThreshold, PitLowerRate, PitUpperRate, BelkaRate, IkzeExitRate, OkiTaxRate, PitLinearRate)
            SELECT 2035, '12345.67', IkzeLimit, IkzeSelfEmployedLimit, OkiLimit,
                PitAllowance, PitThreshold, PitLowerRate, PitUpperRate, BelkaRate, IkzeExitRate, OkiTaxRate, '0.21'
            FROM TaxYearConfigs WHERE Year = 2026
            """);

        await db.Database.MigrateAsync();
        var config = await db.TaxYearConfigs.SingleAsync(c => c.Year == 2035);
        Assert.Equal(12_345.67m, config.IkeLimit);
        Assert.Equal(0.21m, config.PitLinearRate);
        Assert.Equal(0.1126m, config.ZusPensionDisabilityRate);
        Assert.Equal(0.0245m, config.ZusSicknessRate);
        Assert.Equal(282_600m, config.ZusAnnualCap);
        Assert.Equal(3_000m, config.EmploymentKup);
        Assert.Equal(85_528m, config.YoungReliefLimit);
    }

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
        AssertEmploymentDefaults(current);
        var provisional = Row(rows, 2027);
        Assert.True((decimal)provisional["okiLimit"]! > 0m);
        Assert.InRange((decimal)provisional["okiTaxRate"]!, 0m, 1m);
        AssertEmploymentDefaults(provisional);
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
        using var legacyResponse = await admin.PutAsJsonAsync(AdminUrl(year), Config(year));
        legacyResponse.EnsureSuccessStatusCode();
        var inserted = Row(await ListAsync(user), year);
        AssertEmploymentDefaults(inserted);
        Assert.Equal(0.19m, (decimal)inserted["pitLinearRate"]!);

        var revised = Config(year, revised: true);
        revised["pitLinearRate"] = 0.21m;
        revised["zusPensionDisabilityRate"] = 0.10m;
        revised["zusSicknessRate"] = 0.02m;
        revised["zusAnnualCap"] = 310_000m;
        revised["employmentKup"] = 4_000m;
        revised["youngReliefLimit"] = 90_000m;
        using var response = await admin.PutAsJsonAsync(AdminUrl(year), revised);
        response.EnsureSuccessStatusCode();
        AssertConfig(revised, Row(await ListAsync(user), year));
    }

    [Fact]
    public async Task Legacy_update_preserves_custom_settings_and_explicit_zero_replaces_them()
    {
        var (admin, user) = await factory.Users.Value;
        const int year = 2034;
        var optional = new JsonObject
        {
            ["pitLinearRate"] = 0.21m,
            ["zusPensionDisabilityRate"] = 0.10m,
            ["zusSicknessRate"] = 0.20m,
            ["zusAnnualCap"] = 310_000m,
            ["employmentKup"] = 4_000m,
            ["youngReliefLimit"] = 90_000m
        };
        var initial = Config(year);
        foreach (var (key, value) in optional)
            initial[key] = value!.DeepClone();
        using var setup = await admin.PutAsJsonAsync(AdminUrl(year), initial);
        setup.EnsureSuccessStatusCode();

        var legacy = Config(year, revised: true);
        using var legacyUpdate = await admin.PutAsJsonAsync(AdminUrl(year), legacy);
        legacyUpdate.EnsureSuccessStatusCode();
        var saved = (await legacyUpdate.Content.ReadFromJsonAsync<JsonObject>())!;
        AssertConfig(legacy, saved);
        AssertConfig(optional, saved);
        Assert.True(JsonNode.DeepEquals(saved, Row(await ListAsync(user), year)));

        // The submitted pension rate only fails when validated against the stored sickness rate.
        legacy["zusPensionDisabilityRate"] = 0.85m;
        using var invalid = await admin.PutAsJsonAsync(AdminUrl(year), legacy);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.True(JsonNode.DeepEquals(saved, Row(await ListAsync(user), year)));

        foreach (var (key, _) in optional)
            legacy[key] = 0m;
        using var zeroUpdate = await admin.PutAsJsonAsync(AdminUrl(year), legacy);
        zeroUpdate.EnsureSuccessStatusCode();
        AssertConfig(legacy, Row(await ListAsync(user), year));
    }

    public static TheoryData<string, decimal> InvalidUpdates()
    {
        var cases = new TheoryData<string, decimal>
        {
            { "year", 2032 }, { "pitAllowance", -1 }, { "pitThreshold", -1 },
            { "pitThreshold", 34_999 } // Revised allowance is 35,000.
        };
        foreach (var limit in new[] { "ikeLimit", "ikzeLimit", "ikzeSelfEmployedLimit", "okiLimit", "zusAnnualCap", "employmentKup", "youngReliefLimit" })
            cases.Add(limit, -1);
        foreach (var rate in new[] { "pitLowerRate", "pitUpperRate", "pitLinearRate", "belkaRate", "ikzeExitRate", "okiTaxRate", "zusPensionDisabilityRate", "zusSicknessRate" })
        {
            cases.Add(rate, -0.01m);
            cases.Add(rate, 1.01m);
        }
        cases.Add("zusPensionDisabilityRate", 0.99m); // With default sickness rate the sum exceeds 1.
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Admin_cannot_save_an_incomplete_config(bool existing)
    {
        var (admin, user) = await factory.Users.Value;
        var year = existing ? 2036 : 2033;
        JsonObject? before = null;
        if (existing)
        {
            using var setup = await admin.PutAsJsonAsync(AdminUrl(year), Config(year));
            setup.EnsureSuccessStatusCode();
            before = Row(await ListAsync(user), year);
        }

        var config = Config(year, revised: true);
        config.Remove("okiLimit"); // Missing is not the same as an explicit zero limit.
        using var response = await admin.PutAsJsonAsync(AdminUrl(year), config);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var after = await ListAsync(user);
        if (existing)
            Assert.True(JsonNode.DeepEquals(before, Row(after, year)));
        else
            Assert.DoesNotContain(after, row => (int?)row["year"] == year);
    }
}
