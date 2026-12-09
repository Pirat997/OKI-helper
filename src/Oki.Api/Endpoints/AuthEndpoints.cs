using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using Oki.Application;
using Oki.Domain;
using Oki.Infrastructure.Persistence;

namespace Oki.Api.Endpoints;

public record RegisterRequest(string Email, string Password, string? DisplayName);
public record LoginRequest(string Email, string Password);
public record AuthResponse(string Token, string Email, string? DisplayName, IReadOnlyList<string> Roles);

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auth").RequireRateLimiting("auth");

        g.MapPost("/register", async (RegisterRequest r, UserManager<AppUser> users, IConfiguration cfg, IAuditLog audit) =>
        {
            var user = new AppUser { UserName = r.Email, Email = r.Email, DisplayName = r.DisplayName };
            var result = await users.CreateAsync(user, r.Password);
            if (!result.Succeeded)
                return Results.ValidationProblem(result.Errors.GroupBy(e => e.Code)
                    .ToDictionary(x => x.Key, x => x.Select(e => e.Description).ToArray()));
            // The first user of a fresh installation becomes the admin.
            var isFirst = (await users.GetUsersInRoleAsync(Roles.Admin)).Count == 0;
            await users.AddToRoleAsync(user, Roles.User);
            if (isFirst) await users.AddToRoleAsync(user, Roles.Admin);
            await audit.LogAsync("Register", user.Id, isFirst ? "first user, admin" : null);
            return Results.Ok(await ToResponseAsync(user, users, cfg));
        });

        g.MapPost("/login", async (LoginRequest r, UserManager<AppUser> users, IConfiguration cfg, IAuditLog audit) =>
        {
            var user = await users.FindByEmailAsync(r.Email);
            if (user is null)
            {
                await audit.LogAsync("LoginFailed", null, "unknown email");
                return Results.Unauthorized();
            }
            if (await users.IsLockedOutAsync(user))
            {
                await audit.LogAsync("LoginBlocked", user.Id, "locked out");
                return Results.Unauthorized();
            }
            if (!await users.CheckPasswordAsync(user, r.Password))
            {
                await users.AccessFailedAsync(user);
                await audit.LogAsync("LoginFailed", user.Id, "wrong password");
                return Results.Unauthorized();
            }
            await users.ResetAccessFailedCountAsync(user);
            await audit.LogAsync("Login", user.Id);
            return Results.Ok(await ToResponseAsync(user, users, cfg));
        });
    }

    private static async Task<AuthResponse> ToResponseAsync(AppUser u, UserManager<AppUser> users, IConfiguration cfg)
    {
        var roles = (await users.GetRolesAsync(u)).ToList();
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Jwt:Key"]!));
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, u.Id), new(ClaimTypes.Email, u.Email!) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        var token = new JwtSecurityToken(
            issuer: cfg["Jwt:Issuer"], audience: cfg["Jwt:Issuer"], claims: claims,
            expires: DateTime.UtcNow.AddMinutes(cfg.GetValue("Jwt:ExpiryMinutes", 1440)),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new AuthResponse(new JwtSecurityTokenHandler().WriteToken(token), u.Email!, u.DisplayName, roles);
    }
}
