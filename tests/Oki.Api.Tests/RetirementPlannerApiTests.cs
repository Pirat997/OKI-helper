using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Oki.Application;
using Oki.Domain;
using Oki.Infrastructure.Persistence;

namespace Oki.Api.Tests;

public class RetirementPlannerApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Runs = "/api/retirement/runs";
    private static string Project(string wrapper) => $"/api/retirement/planners/{wrapper}/project";
    private static ProjectionInput Input => new(2027, 60, 65, 6000, 0.05m, 0.02m, 0, 123456.78m, Seed: 42);

    [Theory]
    [InlineData("IKE")]
    [InlineData("IKZE")]
    [InlineData("OKI")]
    public async Task Successful_projection_creates_an_encrypted_reproducible_owned_run(string wrapper)
    {
        using var owner = await factory.LoginAsync($"plan-owner-{wrapper}@test.pl");
        using var other = await factory.LoginAsync($"plan-other-{wrapper}@test.pl");
        using var response = await owner.PostAsJsonAsync(Project(wrapper), Input);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var projection = (await response.Content.ReadFromJsonAsync<PlannerProjection>())!;
        var location = $"{Runs}/{projection.Id}";
        Assert.Equal(location, response.Headers.Location?.OriginalString);
        var run = (await owner.GetFromJsonAsync<PlannerRunDetail>(location))!;
        Assert.Equal(wrapper, run.Type);
        Assert.Equal(RetirementProjection.Version, run.EngineVersion);
        var json = JsonSerializerOptions.Web;
        var scenario = run.Input.GetProperty("scenario").Deserialize<ProjectionInput>(json)!;
        var config = run.Input.GetProperty("taxYearConfig").Deserialize<TaxYearConfig>(json)!;
        Assert.Equal(Input, scenario);
        var reproduced = RetirementProjection.Calculate(Enum.Parse<RetirementWrapper>(wrapper), scenario, config);
        Assert.NotNull(projection.Result.Band);
        Assert.Equal(JsonSerializer.Serialize(projection.Result, json), JsonSerializer.Serialize(reproduced, json));
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(reproduced, json), run.Result));
        Assert.Equal(projection.Id, Assert.Single((await owner.GetFromJsonAsync<PlannerRunSummary[]>(Runs))!).Id);
        Assert.Empty((await other.GetFromJsonAsync<PlannerRunSummary[]>(Runs))!);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(location)).StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rawInput = await db.Database.SqlQuery<string>(
            $"SELECT InputJson AS Value FROM CalculationRuns WHERE Id = {projection.Id}").SingleAsync();
        var rawOutput = await db.Database.SqlQuery<string>(
            $"SELECT OutputJson AS Value FROM CalculationRuns WHERE Id = {projection.Id}").SingleAsync();
        Assert.StartsWith("v1:", rawInput);
        Assert.DoesNotContain("123456.78", rawInput);
        Assert.StartsWith("v1:", rawOutput);
        Assert.DoesNotContain("brokerageNet", rawOutput);
    }

    [Fact]
    public async Task Invalid_scenario_unknown_year_and_wrapper_do_not_create_runs()
    {
        using var owner = await factory.LoginAsync("plan-invalid@test.pl");
        foreach (var (wrapper, scenario) in new[] {
            ("IKE", Input with { ExpectedReturn = 7 }), ("IKE", Input with { Year = 4000 }),
            ("OKI", Input with { Year = 2026 }), ("cash", Input), ("1", Input) })
        {
            using var response = await owner.PostAsJsonAsync(Project(wrapper), scenario);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        Assert.Empty((await owner.GetFromJsonAsync<PlannerRunSummary[]>(Runs))!);
    }

    [Fact]
    public async Task Planner_endpoints_require_authentication()
    {
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Project("IKE"), Input)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Runs)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"{Runs}/1")).StatusCode);
    }
}
