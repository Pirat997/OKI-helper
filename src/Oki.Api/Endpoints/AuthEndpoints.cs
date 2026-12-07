using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using Oki.Infrastructure.Persistence;

namespace Oki.Api.Endpoints;

public record RegisterRequest(string Email, string Password, string? DisplayName);
public record LoginRequest(string Email, string Password);
public record AuthResponse(string Token, string Email, string? DisplayName);

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auth");

        g.MapPost("/register", async (RegisterRequest r, UserManager<AppUser> users, IConfiguration cfg) =>
        {
            var user = new AppUser { UserName = r.Email, Email = r.Email, DisplayName = r.DisplayName };
            var result = await users.CreateAsync(user, r.Password);
            if (!result.Succeeded)
                return Results.ValidationProblem(result.Errors.GroupBy(e => e.Code)
                    .ToDictionary(x => x.Key, x => x.Select(e => e.Description).ToArray()));
            return Results.Ok(ToResponse(user, cfg));
        });

        g.MapPost("/login", async (LoginRequest r, UserManager<AppUser> users, IConfiguration cfg) =>
        {
            var user = await users.FindByEmailAsync(r.Email);
            if (user is null || !await users.CheckPasswordAsync(user, r.Password))
                return Results.Unauthorized();
            return Results.Ok(ToResponse(user, cfg));
        });
    }

    private static AuthResponse ToResponse(AppUser u, IConfiguration cfg)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Jwt:Key"]!));
        var token = new JwtSecurityToken(
            issuer: cfg["Jwt:Issuer"], audience: cfg["Jwt:Issuer"],
            claims: [new Claim(ClaimTypes.NameIdentifier, u.Id), new Claim(ClaimTypes.Email, u.Email!)],
            expires: DateTime.UtcNow.AddDays(7),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new AuthResponse(new JwtSecurityTokenHandler().WriteToken(token), u.Email!, u.DisplayName);
    }
}
