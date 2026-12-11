using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Oki.Application;
using Oki.Domain;
using Oki.Infrastructure.Persistence;

namespace Oki.Api.Tests;

public class RetirementComparisonApiTests(SecurityFactory factory) : IClassFixture<SecurityFactory>
{
    private const string Url = "/api/public/retirement-compare";

    private static JsonObject Body(Action<JsonObject>? change = null)
    {
        var body = new JsonObject
        {
            ["currentAge"] = 30, ["retirementAge"] = 65, ["monthlyGrossSalary"] = 10_000m,
            ["monthlyContribution"] = 1_500m, ["expectedReturn"] = 0.06m, ["employmentType"] = "Employment"
        };
        change?.Invoke(body);
        return body;
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    [Fact]
    public async Task Anonymous_request_returns_the_comparison_and_persists_nothing()
    {
        using var anonymous = factory.CreateClient();
        int Runs()
        {
            using var scope = factory.Services.CreateScope();
            return scope.ServiceProvider.GetRequiredService<AppDbContext>().CalculationRuns.Count();
        }
        var before = Runs();
        using var response = await anonymous.PostAsJsonAsync(Url, Body());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = (await response.Content.ReadFromJsonAsync<JsonElement>());
        Assert.Equal(RetirementComparison.Version, result.GetProperty("engineVersion").GetString());
        Assert.Equal(7, result.GetProperty("strategies").GetArrayLength());
        Assert.Equal([5, 10, 15, 35], result.GetProperty("horizons").EnumerateArray().Select(h => h.GetInt32()));
        Assert.Equal(7, result.GetProperty("rankings")[3].GetProperty("ranking").GetArrayLength());
        Assert.Equal(result.GetProperty("rankings")[3].GetProperty("bestId").GetString(), result.GetProperty("recommendedId").GetString());
        var assumptions = result.GetProperty("assumptions");
        Assert.Equal(2027, assumptions.GetProperty("taxYear").GetInt32());
        Assert.Equal(18_000m, assumptions.GetProperty("yearlyTotal").GetDecimal());
        Assert.Equal(0.19m, assumptions.GetProperty("pitLinearRate").GetDecimal());
        Assert.Equal(before, Runs());
    }

    [Theory]
    [InlineData("SelfEmployedScale")]
    [InlineData("selfemployedlinear")]
    public async Task Employment_types_are_accepted_case_insensitively(string type)
    {
        using var anonymous = factory.CreateClient();
        using var response = await anonymous.PostAsJsonAsync(Url, Body(b => b["employmentType"] = type));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(16_956m, result.GetProperty("assumptions").GetProperty("ikzeYearlyCap").GetDecimal());
    }

    public static TheoryData<string, string, object?> InvalidFields() => new()
    {
        { "currentAge", "currentAge", 17 },
        { "retirementAge", "retirementAge", 30 },
        { "retirementAge", "retirementAge", 101 },
        { "monthlyGrossSalary", "monthlyGrossSalary", -1 },
        { "monthlyContribution", "monthlyContribution", 0 },
        { "expectedReturn", "expectedReturn", 0.5 },
        { "employmentType", "employmentType", "Freelancer" },
        { "employmentType", "employmentType", "7" },
        { "employmentType", "employmentType", null },
        { "ikeYearlyCap", "ikeYearlyCap", 28_261 },
        { "ikzeYearlyCap", "ikzeYearlyCap", 11_305 },
        { "ikzeYearlyCap", "ikzeYearlyCap", -1 },
    };

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task Invalid_input_returns_a_validation_problem(string name, string field, object? value)
    {
        using var anonymous = factory.CreateClient();
        using var response = await anonymous.PostAsJsonAsync(Url, Body(b => b[field] = JsonValue.Create(value)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty(name, out var messages), problem.ToString());
        Assert.NotEmpty(messages.EnumerateArray());
    }

    [Fact]
    public async Task Self_employed_ikze_cap_may_use_the_higher_limit()
    {
        using var anonymous = factory.CreateClient();
        using var ok = await anonymous.PostAsJsonAsync(Url, Body(b =>
        {
            b["employmentType"] = "SelfEmployedLinear"; b["ikzeYearlyCap"] = 16_956;
        }));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        using var tooHigh = await anonymous.PostAsJsonAsync(Url, Body(b => b["ikzeYearlyCap"] = 16_956));
        Assert.Equal(HttpStatusCode.BadRequest, tooHigh.StatusCode);
    }

    [Fact]
    public async Task Missing_tax_configuration_for_the_start_year_is_a_clear_400()
    {
        using var future = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IClock>();
            s.AddSingleton<IClock>(new FixedClock(new DateTimeOffset(2041, 3, 1, 0, 0, 0, TimeSpan.Zero)));
        })).CreateClient();
        using var response = await future.PostAsJsonAsync(Url, Body());
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("2041", problem.GetProperty("errors").GetProperty("taxYear")[0].GetString());
    }

    [Fact]
    public async Task Public_endpoint_is_rate_limited_per_ip()
    {
        using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:PublicPermitPerMinute", "2")).CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await limited.PostAsJsonAsync(Url, Body())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await limited.PostAsJsonAsync(Url, Body())).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await limited.PostAsJsonAsync(Url, Body())).StatusCode);
    }

    [Fact]
    public async Task Admin_can_store_the_linear_rate_and_invalid_values_are_rejected()
    {
        var (admin, _) = await factory.Users.Value;
        var rows = await admin.GetFromJsonAsync<JsonObject[]>("/api/retirement/tax-years");
        Assert.All(rows!.Where(r => (int)r["year"]! is 2026 or 2027), r => Assert.Equal(0.19m, (decimal)r["pitLinearRate"]!));

        var config = new JsonObject
        {
            ["year"] = 2028, ["ikeLimit"] = 30_000m, ["ikzeLimit"] = 12_000m, ["ikzeSelfEmployedLimit"] = 18_000m,
            ["okiLimit"] = 100_000m, ["pitAllowance"] = 30_000m, ["pitThreshold"] = 120_000m, ["pitLowerRate"] = 0.12m,
            ["pitUpperRate"] = 0.32m, ["belkaRate"] = 0.19m, ["ikzeExitRate"] = 0.10m, ["okiTaxRate"] = 0.0085m,
            ["pitLinearRate"] = 0.17m
        };
        using var saved = await admin.PutAsJsonAsync("/api/admin/tax-years/2028", config);
        saved.EnsureSuccessStatusCode();
        var stored = (await admin.GetFromJsonAsync<JsonObject[]>("/api/retirement/tax-years"))!.Single(r => (int)r["year"]! == 2028);
        Assert.Equal(0.17m, (decimal)stored["pitLinearRate"]!);

        config["pitLinearRate"] = 1.5m;
        using var invalid = await admin.PutAsJsonAsync("/api/admin/tax-years/2028", config);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }
}
