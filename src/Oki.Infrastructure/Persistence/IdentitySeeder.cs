using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Oki.Domain;

namespace Oki.Infrastructure.Persistence;

public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var r in new[] { Roles.User, Roles.Admin })
            if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new IdentityRole(r));

        // Databases that predate roles: make the first registered user (oldest row) the admin.
        var users = services.GetRequiredService<UserManager<AppUser>>();
        if ((await users.GetUsersInRoleAsync(Roles.Admin)).Count > 0) return;
        var db = services.GetRequiredService<AppDbContext>();
        var firstId = (await db.Database.SqlQueryRaw<string>("SELECT Id AS Value FROM AspNetUsers ORDER BY rowid LIMIT 1").ToListAsync()).FirstOrDefault();
        if (firstId is null) return;
        var first = await users.FindByIdAsync(firstId);
        if (first is null) return;
        await users.AddToRoleAsync(first, Roles.Admin);
        if (!await users.IsInRoleAsync(first, Roles.User)) await users.AddToRoleAsync(first, Roles.User);
    }
}
