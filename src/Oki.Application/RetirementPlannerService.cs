using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Oki.Domain;

namespace Oki.Application;

public record PlannerRunSummary(int Id, string Type, string EngineVersion, DateTimeOffset CreatedAt);
public record PlannerRunDetail(int Id, string Type, string EngineVersion, DateTimeOffset CreatedAt,
    JsonElement Input, JsonElement Result);
public record PlannerProjection(int Id, string EngineVersion, ProjectionResult Result);

public class RetirementPlannerService(IAppDbContext db, ICurrentUser user, IClock clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<PlannerProjection>> ProjectAsync(string wrapper, ProjectionInput input, CancellationToken ct)
    {
        if (!Enum.TryParse<RetirementWrapper>(wrapper, true, out var kind)
            || !string.Equals(kind.ToString(), wrapper, StringComparison.OrdinalIgnoreCase) || !Enum.IsDefined(kind))
            return Result<PlannerProjection>.Invalid(new() { ["wrapper"] = ["Choose IKE, IKZE or OKI."] });
        var config = await db.TaxYearConfigs.AsNoTracking().SingleOrDefaultAsync(x => x.Year == input.Year, ct);
        if (config is null)
            return Result<PlannerProjection>.Invalid(new() { ["year"] = ["No tax configuration for this year."] });

        ProjectionResult result;
        try { result = RetirementProjection.Calculate(kind, input, config); }
        catch (ArgumentException e)
        {
            return Result<PlannerProjection>.Invalid(new() { ["projection"] = [e.Message] });
        }

        var run = new CalculationRun
        {
            Type = kind.ToString(), UserId = user.UserId, CreatedAt = clock.UtcNow,
            EngineVersion = RetirementProjection.Version,
            InputJson = JsonSerializer.Serialize(new { scenario = input, taxYearConfig = config }, Json),
            OutputJson = JsonSerializer.Serialize(result, Json)
        };
        db.CalculationRuns.Add(run);
        await db.SaveChangesAsync(ct);
        return Result<PlannerProjection>.Ok(new(run.Id, run.EngineVersion, result));
    }

    private IQueryable<CalculationRun> OwnRuns => db.CalculationRuns.AsNoTracking().Where(r => r.UserId == user.UserId
        && (r.Type == "IKE" || r.Type == "IKZE" || r.Type == "OKI"));

    public Task<List<PlannerRunSummary>> ListAsync(CancellationToken ct) => OwnRuns.OrderByDescending(r => r.Id)
        .Take(100).Select(r => new PlannerRunSummary(r.Id, r.Type, r.EngineVersion, r.CreatedAt)).ToListAsync(ct);

    public async Task<Result<PlannerRunDetail>> GetAsync(int id, CancellationToken ct)
    {
        var run = await OwnRuns.SingleOrDefaultAsync(r => r.Id == id, ct);
        return run is null ? Result<PlannerRunDetail>.NotFound() : Result<PlannerRunDetail>.Ok(
            new(run.Id, run.Type, run.EngineVersion, run.CreatedAt,
                JsonSerializer.Deserialize<JsonElement>(run.InputJson), JsonSerializer.Deserialize<JsonElement>(run.OutputJson)));
    }
}
