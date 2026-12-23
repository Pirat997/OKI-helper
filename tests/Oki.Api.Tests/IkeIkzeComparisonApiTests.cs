using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Oki.Application;
using Oki.Infrastructure.Persistence;

namespace Oki.Api.Tests;

public class IkeIkzeComparisonApiTests(SecurityFactory factory) : IClassFixture<SecurityFactory>
{
    private const string Url = "/api/public/ike-ikze-compare";

    private static JsonObject Body() => new()
    {
        ["currentAge"] = 30, ["retirementAge"] = 65, ["monthlyGrossSalary"] = 10_000m,
        ["monthlyBudget"] = 1_500m, ["expectedReturn"] = 0.06m, ["employmentType"] = "Employment"
    };

    private sealed class FixedClock(int year) : IClock
    {
        public DateTimeOffset UtcNow => new(year, 3, 1, 0, 0, 0, TimeSpan.Zero);
    }

    private WebApplicationFactory<Program> AtYear(int year, int permitLimit = 30) =>
        factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:PublicPermitPerMinute", permitLimit.ToString())
            .ConfigureServices(s =>
            {
                s.RemoveAll<IClock>();
                s.AddSingleton<IClock>(new FixedClock(year));
            }));

    [Fact]
    public async Task Anonymous_comparison_uses_current_year_and_does_not_store_runs()
    {
        using var dated = AtYear(2026);
        using var anonymous = dated.CreateClient();
        int Runs()
        {
            using var scope = dated.Services.CreateScope();
            return scope.ServiceProvider.GetRequiredService<AppDbContext>().CalculationRuns.Count();
        }

        var before = Runs();
        using var response = await anonymous.PostAsJsonAsync(Url, Body());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        var assumptions = result.GetProperty("assumptions");
        Assert.Equal(2026, assumptions.GetProperty("taxYear").GetInt32());
        Assert.False(assumptions.TryGetProperty("okiLimit", out _));
        Assert.False(assumptions.TryGetProperty("okiTaxRate", out _));
        var sensitivity = result.GetProperty("salarySensitivity");
        var modes = sensitivity.GetProperty("modes").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Brokerage", "IKE", "IKZE", "Spent" },
            modes.Select(mode => mode.GetProperty("refundMode").GetString()).Order(StringComparer.Ordinal));
        var reinvested = modes.Single(mode => mode.GetProperty("refundMode").GetString() == "Brokerage");
        var bands = reinvested.GetProperty("ikzeRecommendationBands").EnumerateArray().ToArray();
        Assert.NotEmpty(bands);
        Assert.All(bands, band =>
        {
            Assert.InRange(band.GetProperty("fromIncome").GetDecimal(), sensitivity.GetProperty("minIncome").GetDecimal(),
                band.GetProperty("toIncome").GetDecimal());
            Assert.InRange(band.GetProperty("toIncome").GetDecimal(), sensitivity.GetProperty("minIncome").GetDecimal(),
                sensitivity.GetProperty("maxIncome").GetDecimal());
            Assert.Contains(band.GetProperty("fromInclusive").ValueKind, new[] { JsonValueKind.True, JsonValueKind.False });
            Assert.Contains(band.GetProperty("toInclusive").ValueKind, new[] { JsonValueKind.True, JsonValueKind.False });
        });
        Assert.Equal(before, Runs());
        using var legacy = await anonymous.PostAsJsonAsync("/api/public/retirement-compare", Body());
        Assert.Equal(HttpStatusCode.NotFound, legacy.StatusCode);
    }

    [Fact]
    public async Task Ikze_refund_mode_uses_employee_cap_and_exposes_next_year_deposits_and_overflow()
    {
        using var dated = AtYear(2026);
        using var anonymous = dated.CreateClient();
        var body = Body();
        body["currentAge"] = 60;
        body["monthlyGrossSalary"] = 20_000m;
        body["monthlyBudget"] = 750m;
        body["expectedReturn"] = 0m;
        using var response = await anonymous.PostAsJsonAsync(Url, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(11_304m, result.GetProperty("assumptions").GetProperty("ikzeLimit").GetDecimal());
        var options = result.GetProperty("options").EnumerateArray().ToArray();
        Assert.Equal(12, options.Length);
        var option = Assert.Single(options, x => x.GetProperty("id").GetString() == "IKZE"
            && x.GetProperty("refundMode").GetString() == "IKZE");
        Assert.Equal(9_000m, option.GetProperty("yearlySplit").GetProperty("ikze").GetDecimal());
        Assert.Equal(45_000m, option.GetProperty("contributions").GetDecimal());
        var years = option.GetProperty("years").EnumerateArray().ToArray();
        Assert.Equal(5, years.Length);
        Assert.Equal(new[] { 2026, 2027, 2028, 2029, 2030 },
            years.Select(y => y.GetProperty("year").GetInt32()));
        Assert.Equal(new[] { 9_000m, 11_304m, 11_304m, 11_304m, 11_304m }, Amounts("ikzeContribution"));
        Assert.Equal(new[] { 0m, 2_304m, 2_304m, 2_304m, 2_304m }, Amounts("refundToIkze"));
        Assert.Equal(new[] { 0m, 576m, 1_313.28m, 1_313.28m, 1_313.28m }, Amounts("refundToBrokerage"));
        Assert.Equal(new[] { 2_880m, 3_617.28m, 3_617.28m, 3_617.28m, 3_617.28m }, Amounts("refund"));
        Assert.Equal(3_617.28m, years[^1].GetProperty("refundReceivable").GetDecimal());
        Assert.Equal(56_927.52m, option.GetProperty("net").GetDecimal());

        var sensitivity = result.GetProperty("salarySensitivity");
        var mode = Assert.Single(sensitivity.GetProperty("modes").EnumerateArray(),
            x => x.GetProperty("refundMode").GetString() == "IKZE");
        var point = Assert.Single(mode.GetProperty("points").EnumerateArray(),
            x => x.GetProperty("income").GetDecimal() == 20_000m);
        Assert.Equal(option.GetProperty("net").GetDecimal(), point.GetProperty("ikzeNet").GetDecimal());

        IEnumerable<decimal> Amounts(string name) => years.Select(y => y.GetProperty(name).GetDecimal());
    }

    [Theory]
    [InlineData("employmentType", "0")]
    [InlineData("employmentType", "Employment, Employment")]
    [InlineData("monthlyGrossSalary", null)]
    [InlineData("expectedReturn", null)]
    [InlineData("monthlyBudget", null)]
    public async Task Invalid_input_returns_field_errors(string field, string? value)
    {
        using var dated = AtYear(2026);
        using var anonymous = dated.CreateClient();
        var body = Body();
        body[field] = value;
        using var response = await anonymous.PostAsJsonAsync(Url, body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), problem.ToString());
    }

    [Fact]
    public async Task Missing_current_year_is_a_clear_validation_error()
    {
        using var dated = AtYear(2041);
        using var anonymous = dated.CreateClient();
        using var response = await anonymous.PostAsJsonAsync(Url, Body());
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("2041", problem.GetProperty("errors").GetProperty("taxYear")[0].GetString());
    }

    [Theory]
    [InlineData("SelfEmployedScale")]
    [InlineData("selfemployedlinear")]
    public async Task Self_employed_users_can_supply_taxable_income_instead_of_salary(string type)
    {
        using var dated = AtYear(2026);
        using var anonymous = dated.CreateClient();
        var body = Body();
        body["employmentType"] = type;
        body.Remove("monthlyGrossSalary");
        body["yearlyTaxableIncome"] = 120_000m;
        using var response = await anonymous.PostAsJsonAsync(Url, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Public_tax_year_returns_configured_figures_and_both_routes_are_limited()
    {
        using var dated = AtYear(2026, 3);
        using var anonymous = dated.CreateClient();
        var oki = await anonymous.GetFromJsonAsync<JsonElement>("/api/public/tax-years/2027");
        Assert.Equal(100_000m, oki.GetProperty("okiLimit").GetDecimal());
        Assert.Equal(0.0085m, oki.GetProperty("okiTaxRate").GetDecimal());
        using var missing = await anonymous.GetAsync("/api/public/tax-years/2041");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var comparison = await anonymous.PostAsJsonAsync(Url, Body());
        Assert.Equal(HttpStatusCode.OK, comparison.StatusCode);
        using var limited = await anonymous.GetAsync("/api/public/tax-years/2027");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }
}
