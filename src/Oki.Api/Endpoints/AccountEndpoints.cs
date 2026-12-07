using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Oki.Api.Data;
using Oki.Api.Domain;

namespace Oki.Api.Endpoints;

public record AccountRequest(AccountType Type, string Name, string? Provider, DateOnly? OpenedOn);
public record AccountDto(int Id, AccountType Type, string Name, string? Provider, DateOnly? OpenedOn);

public static class AccountEndpoints
{
    private static AccountDto ToDto(InvestmentAccount a) => new(a.Id, a.Type, a.Name, a.Provider, a.OpenedOn);

    public static void MapAccounts(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/accounts").RequireAuthorization();

        g.MapGet("/", async (ClaimsPrincipal u, AppDbContext db) =>
        {
            var id = u.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var list = await db.Accounts.Where(a => a.UserId == id).OrderBy(a => a.Type).ToListAsync();
            return list.Select(ToDto);
        });

        g.MapGet("/{id:int}", async (int id, ClaimsPrincipal u, AppDbContext db) =>
        {
            var uid = u.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var a = await db.Accounts.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid);
            return a is null ? Results.NotFound() : Results.Ok(ToDto(a));
        });

        g.MapPost("/", async (AccountRequest r, ClaimsPrincipal u, AppDbContext db) =>
        {
            var uid = u.FindFirstValue(ClaimTypes.NameIdentifier)!;
            if (string.IsNullOrWhiteSpace(r.Name)) return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name is required"] });
            if (await db.Accounts.AnyAsync(a => a.UserId == uid && a.Type == r.Type))
                return Results.Conflict(new { error = $"You already have an {r.Type} account." });
            var a = new InvestmentAccount { UserId = uid, Type = r.Type, Name = r.Name.Trim(), Provider = r.Provider, OpenedOn = r.OpenedOn };
            db.Accounts.Add(a);
            await db.SaveChangesAsync();
            return Results.Created($"/api/accounts/{a.Id}", ToDto(a));
        });

        g.MapPut("/{id:int}", async (int id, AccountRequest r, ClaimsPrincipal u, AppDbContext db) =>
        {
            var uid = u.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var a = await db.Accounts.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid);
            if (a is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(r.Name)) return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name is required"] });
            if (r.Type != a.Type && await db.Accounts.AnyAsync(x => x.UserId == uid && x.Type == r.Type))
                return Results.Conflict(new { error = $"You already have an {r.Type} account." });
            a.Type = r.Type; a.Name = r.Name.Trim(); a.Provider = r.Provider; a.OpenedOn = r.OpenedOn;
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(a));
        });

        g.MapDelete("/{id:int}", async (int id, ClaimsPrincipal u, AppDbContext db) =>
        {
            var uid = u.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var a = await db.Accounts.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid);
            if (a is null) return Results.NotFound();
            db.Accounts.Remove(a);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}
