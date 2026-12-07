using Microsoft.AspNetCore.Identity;

namespace Oki.Infrastructure.Persistence;

public class AppUser : IdentityUser
{
    public string? DisplayName { get; set; }
}
